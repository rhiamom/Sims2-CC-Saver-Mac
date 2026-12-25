namespace CCSaver.Core;

/// <summary>What the controller needs from a front end (the Avalonia window, or a test script).</summary>
public interface IUi
{
    /// <summary>One-line progress/status text. May be called from any thread.</summary>
    void Status(string text);
    /// <summary>Asks a question; returns the index of the button chosen.</summary>
    Task<int> Ask(string title, string message, params string[] buttons);
    /// <summary>Shows the missing files with checkboxes (all ticked); returns the ticked paths.</summary>
    Task<IReadOnlyList<string>> ChooseFilesToPutBack(IReadOnlyList<MissingFile> missing, IReadOnlyList<string> changed);
    Task<string?> PickFolder(string title);
}

public sealed class Controller(IUi ui, Store store)
{
    public string? Downloads { get; private set; }
    public TimeSpan QuietPeriod { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan StartTimeout { get; set; } = TimeSpan.FromMinutes(3);
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    private Task Tell(string title, string message) => ui.Ask(title, message, "OK");

    // ------------------------------------------------------------------ startup

    /// <summary>Finds Downloads, gets permission, and picks up an unfinished session. False = quit.</summary>
    public async Task<bool> StartupAsync()
    {
        if (!await LocateDownloadsAsync()) return false;
        if (!await EnsureAccessAsync()) return false;

        var session = store.LoadSession();
        if (session != null && session.Stage != SessionStage.Kept)
            await ResumeUncheckedAsync(session);

        await OfferToRemoveStrayClonesAsync();
        ui.Status(Idle());
        return true;
    }

    private async Task<bool> LocateDownloadsAsync()
    {
        var found = DownloadsLocator.Find();
        while (found == null)
        {
            int choice = await ui.Ask("Where is your Downloads folder?",
                "Sims 2 CC Saver couldn't find The Sims 2's Downloads folder in the usual places.\n\n" +
                "Please choose it. For the App Store Super Collection it's in\n" +
                "~/Library/Containers/com.aspyr.sims2.appstore/Data/Library/Application Support/Aspyr/The Sims 2/Downloads",
                "Choose folder…", "Quit");
            if (choice != 0) return false;
            var picked = await ui.PickFolder("Choose The Sims 2's Downloads folder");
            if (picked != null && Directory.Exists(picked))
            {
                found = TreeScanner.Normalize(picked);
                DownloadsLocator.Remember(found);
            }
        }
        SetDownloads(found);
        return true;
    }

    private void SetDownloads(string path)
    {
        Downloads = path;
        store.Protected.Clear();
        store.Protected.Add(path);
    }

    /// <summary>Where macOS's permission for CC Saver lives, in words for the person using the app.</summary>
    private const string PermissionHowTo =
        "Click Open System Settings, then turn on Sims 2 CC Saver under " +
        "Privacy & Security › Files and Folders. " +
        "(macOS may also show a small notification in the top-right corner of your screen; " +
        "you can ignore it and use the button instead.)";

    private async Task<bool> EnsureAccessAsync()
    {
        if (!File.Exists(store.ExplainedFlag) && Downloads!.Contains("/Library/Containers/"))
        {
            await Tell("macOS will ask for permission",
                "Your Downloads folder is inside The Sims 2's own storage, so macOS needs your permission " +
                "before Sims 2 CC Saver can make its safety copy of Downloads and put files back.\n\n" +
                "CC Saver will check now. If macOS hasn't allowed it yet, the next screen has a button " +
                "that opens the right place in System Settings.");
            Directory.CreateDirectory(store.Root);
            File.WriteAllText(store.ExplainedFlag, "");
        }

        while (true)
        {
            ui.Status("Checking that CC Saver can use your Downloads folder…");
            var result = await Task.Run(() => Permission.Check(Downloads!));
            if (result == AccessResult.NotFound)
            {
                await Tell("Downloads folder is missing", $"This folder isn't there any more:\n{Downloads}");
                return await LocateDownloadsAsync() && await EnsureAccessAsync();
            }

            // Reading alone may be allowed; making the safety copy is what needs the permission.
            int errno = result == AccessResult.Ok
                ? await Task.Run(() => Permission.CloneProbe(Downloads!, store.Root))
                : Native.EPERM;
            if (errno == 0) return true;

            store.Log(result == AccessResult.Ok ? $"Clone probe refused (errno {errno})" : "Permission denied reading Downloads");
            int pick = await ui.Ask("CC Saver needs your permission",
                "macOS isn't letting Sims 2 CC Saver make its safety copy of The Sims 2's Downloads folder yet.\n\n" +
                PermissionHowTo + "\n\nThen click Try Again.",
                "Open System Settings", "Try Again", "Quit");
            if (pick == 0) Permission.OpenPrivacySettings();
            else if (pick == 2) return false;
        }
    }

    private async Task ResumeUncheckedAsync(Session session)
    {
        if (session.DownloadsPath != Downloads && Directory.Exists(session.DownloadsPath))
            SetDownloads(session.DownloadsPath);

        if (session.Stage == SessionStage.Reviewing)
        {
            ui.Status("You hadn't finished choosing which files to put back last time.");
            await CheckAsync(session);
            return;
        }

        var game = GameWatcher.FindGameApp();
        if (game != null && GameWatcher.IsRunning(game))
        {
            store.Log("Startup: unchecked session, game still running; waiting");
            ui.Status("The Sims 2 is still running. CC Saver will check your Downloads when you quit the game.");
            await GameWatcher.WaitForQuitAsync(game, QuietPeriod, TimeSpan.MaxValue, PollInterval, default, GameRunningChanged);
            await CheckAsync(session);
            return;
        }

        int choice = await ui.Ask("Last game session wasn't checked",
            $"CC Saver made a safety copy of Downloads on {session.StartedLocal:MMMM d 'at' h:mm tt}, " +
            "but it closed (or your Mac restarted) before it could check what the game removed.\n\n" +
            "Check your Downloads now?",
            "Check Now", "Later");
        if (choice == 0) await CheckAsync(session);
    }

    private async Task OfferToRemoveStrayClonesAsync()
    {
        var keep = store.LoadSession()?.ClonePath is { } p ? TreeScanner.Normalize(p) : null;
        var strays = store.ListClones().Where(c => c != keep).ToList();
        if (strays.Count == 0) return;

        int choice = await ui.Ask("Old safety copies found",
            $"CC Saver found {strays.Count} old safety cop{(strays.Count == 1 ? "y" : "ies")} of Downloads " +
            "that no session is using:\n\n" +
            string.Join("\n", strays.Select(Path.GetFileName)) +
            "\n\nRemove them? This doesn't touch your game's Downloads folder.",
            "Remove", "Keep");
        if (choice != 0) return;
        foreach (var s in strays)
        {
            try { store.RemoveClone(s); }
            catch (FriendlyException ex) { await Tell("Couldn't remove a safety copy", ex.Message); }
        }
    }

    // ------------------------------------------------------------------ play

    public async Task PlayAsync()
    {
        if (Downloads == null && !await LocateDownloadsAsync()) return;
        var session = store.LoadSession();
        if (session != null)
        {
            if (session.Stage != SessionStage.Kept)
            {
                ui.Status("Your last game session hasn't been checked yet. Checking it first…");
                await CheckAsync(session);
                return;
            }

            int choice = await ui.Ask("Last session's safety copy",
                $"The safety copy from {session.StartedLocal:MMMM d} still holds " +
                $"{session.NotPutBack.Count} file{(session.NotPutBack.Count == 1 ? "" : "s")} you didn't put back. " +
                "Starting a new game session removes it.",
                "Remove It and Play", "Show Those Files Again", "Cancel");
            if (choice == 1) { await CheckAsync(session); return; }
            if (choice != 0) { ui.Status(Idle()); return; }
            try { store.RemoveClone(session.ClonePath); }
            catch (FriendlyException ex) { await Tell("Couldn't remove the old safety copy", ex.Message); return; }
            store.ClearSession();
        }

        var game = GameWatcher.FindGameApp();
        if (game == null)
        {
            await Tell("Can't find The Sims 2", "CC Saver couldn't find The Sims 2 app. Is the Super Collection in your Applications folder?");
            ui.Status(Idle());
            return;
        }
        if (GameWatcher.IsRunning(game))
        {
            await Tell("The Sims 2 is already open",
                "Please quit The Sims 2 first, then start it from CC Saver, " +
                "so CC Saver can make its safety copy before the game starts.");
            ui.Status(Idle());
            return;
        }
        if (Permission.Check(Downloads!) != AccessResult.Ok && !await EnsureAccessAsync()) return;

        // 1. Clone and check the clone. If either fails, the game is not started.
        string clonePath;
        while (true)
        {
            clonePath = store.NewClonePath();
            var error = await MakeVerifiedCloneAsync(clonePath);
            if (error == null) break;
            int choice = await ui.Ask("The game wasn't started",
                "CC Saver didn't start The Sims 2, because it couldn't make a complete safety copy of Downloads.\n\n" + error,
                "Try Again", "OK");
            if (choice != 0) { ui.Status(Idle()); return; }
        }
        await ContinuePlayAsync(game, clonePath);
    }

    /// <summary>Makes and verifies the clone. Returns null on success, or the plain-English reason.</summary>
    private async Task<string?> MakeVerifiedCloneAsync(string clonePath)
    {
        ui.Status("Making a safety copy of Downloads…");
        try
        {
            await Task.Run(() => Cloner.CloneTree(Downloads!, clonePath));
            ui.Status("Checking the safety copy is complete…");
            int files = 0, links = 0;
            var problems = await Task.Run(() => Cloner.VerifyClone(Downloads!, clonePath, out files, out links));
            if (problems.Count > 0)
            {
                TryRemovePartial(clonePath);
                throw new FriendlyException(
                    $"The safety copy didn't match Downloads ({problems.Count} difference{(problems.Count == 1 ? "" : "s")}):\n\n" +
                    string.Join("\n", problems.Take(10)) + (problems.Count > 10 ? "\n…" : ""));
            }
            store.Log($"Cloned {files} files from {Downloads} to {clonePath}");
            if (links > 0)
                store.Log($"Note: {links} item(s) in Downloads are links to other places; their targets aren't copied");
        }
        catch (Exception ex)
        {
            if (ex is not FriendlyException) TryRemovePartial(clonePath);
            store.Log($"Clone failed: {ex.Message}");
            return Restorer.Plain(ex);
        }
        return null;
    }

    private async Task ContinuePlayAsync(string game, string clonePath)
    {
        var session = new Session
        {
            DownloadsPath = Downloads!, ClonePath = clonePath,
            StartedLocal = DateTime.Now, Stage = SessionStage.Cloned,
        };
        store.SaveSession(session);

        // 2. Launch and wait for the game to quit completely.
        try
        {
            GameWatcher.Launch(game);
        }
        catch (FriendlyException ex)
        {
            store.Log($"Launch failed: {ex.Message}");
            TryRemovePartial(clonePath);
            store.ClearSession();
            await Tell("The game didn't start", ex.Message);
            ui.Status(Idle());
            return;
        }
        session.Stage = SessionStage.GameLaunched;
        store.SaveSession(session);
        store.Log("Game launched");
        ui.Status(RunningText);

        while (await GameWatcher.WaitForQuitAsync(game, QuietPeriod, StartTimeout, PollInterval, default, GameRunningChanged) == WaitResult.NeverStarted)
        {
            int choice = await ui.Ask("Did the game start?",
                "CC Saver hasn't seen The Sims 2 running yet.",
                "Keep Waiting", "Check Downloads Now");
            if (choice == 1) break;
        }
        store.Log("Game quit");
        await CheckAsync(session);
    }

    private void TryRemovePartial(string clonePath)
    {
        try { store.RemoveClone(clonePath); } catch { /* reported as a stray clone next time */ }
    }

    // ------------------------------------------------------------------ check + put back

    public async Task CheckAsync(Session session)
    {
        var downloads = session.DownloadsPath;
        if (!Directory.Exists(session.ClonePath))
        {
            store.Log($"Clone missing: {session.ClonePath}");
            await Tell("Safety copy is missing",
                $"CC Saver can't check this session, because its safety copy isn't there any more:\n{session.ClonePath}");
            store.ClearSession();
            ui.Status(Idle());
            return;
        }

        CompareResult result;
        try
        {
            ui.Status("Checking your Downloads…");
            var progress = new Progress<string>(ui.Status);
            result = await Task.Run(() => Comparer.Compare(session.ClonePath, downloads, progress));
        }
        catch (Exception ex)
        {
            store.Log($"Check failed: {ex.Message}");
            await Tell("The check didn't finish",
                "CC Saver couldn't finish comparing Downloads with the safety copy. " +
                "The safety copy is kept, so you can try again by clicking Play or reopening CC Saver.\n\n" +
                Restorer.Plain(ex));
            ui.Status(Idle());
            return;
        }
        store.Log($"Checked {result.FilesChecked} files: {result.Missing.Count} missing, " +
                  $"{result.MovedOrRenamed} moved/renamed, {result.Changed.Count} changed");

        if (result.Missing.Count == 0)
        {
            await RemoveSessionCloneAsync(session);
            ui.Status("All your CC is still there. " +
                      (result.MovedOrRenamed > 0 ? $"({result.MovedOrRenamed} file(s) were moved or renamed.) " : "") +
                      Idle());
            return;
        }

        session.Stage = SessionStage.Reviewing;
        store.SaveSession(session);
        ui.Status($"The game removed {result.Missing.Count} file{(result.Missing.Count == 1 ? "" : "s")} from Downloads.");
        var ticked = await ui.ChooseFilesToPutBack(result.Missing, result.Changed);

        var progressPut = new Progress<string>(ui.Status);
        var outcomes = await Task.Run(() => Restorer.PutBack(session.ClonePath, downloads, ticked, progressPut));
        foreach (var o in outcomes) store.Log($"{(o.Ok ? "Put back" : "NOT put back")}: {o.RelPath} — {o.Message}");

        var failed = outcomes.Where(o => !o.Ok).ToList();
        var tickedSet = ticked.ToHashSet(StringComparer.Ordinal);
        var notPutBack = result.Missing.Select(m => m.RelPath).Where(r => !tickedSet.Contains(r))
                                       .Concat(failed.Select(f => f.RelPath)).ToList();

        int ok = outcomes.Count(o => o.Ok);
        var summary = $"Put back {ok} file{(ok == 1 ? "" : "s")}.";
        if (failed.Count > 0)
        {
            await Tell("Some files couldn't be put back",
                summary + "\n\nThese weren't put back:\n\n" +
                string.Join("\n", failed.Select(f => $"• {f.RelPath}\n   {f.Message}")) +
                "\n\nThe safety copy is kept, so nothing is lost.");
        }

        if (notPutBack.Count == 0)
        {
            await RemoveSessionCloneAsync(session);
            ui.Status(summary + " " + Idle());
        }
        else
        {
            session.Stage = SessionStage.Kept;
            session.NotPutBack = notPutBack;
            store.SaveSession(session);
            ui.Status(summary + $" The safety copy is kept until you next play, in case you want " +
                      $"the {notPutBack.Count} other file{(notPutBack.Count == 1 ? "" : "s")} back. " + Idle());
        }
    }

    private async Task RemoveSessionCloneAsync(Session session)
    {
        try
        {
            await Task.Run(() => store.RemoveClone(session.ClonePath));
            store.ClearSession();
        }
        catch (FriendlyException ex)
        {
            store.ClearSession();   // it'll be offered as an old safety copy next time
            await Tell("Couldn't remove the safety copy", ex.Message);
        }
    }

    private const string RunningText =
        "The Sims 2 is running. Have fun! CC Saver will check your Downloads when you quit the game.";

    private void GameRunningChanged(bool running) => ui.Status(running
        ? RunningText
        : "The Sims 2 has closed. Making sure it has fully quit, then checking your Downloads. This takes a few seconds…");

    private static string Idle() => "Click Play to start The Sims 2.";
}
