// Headless tests for Sims 2 CC Saver. Runs ONLY on dummy folders under the work folder given.
//   dotnet run --project CCSaver.SmokeTest -- <work-folder> <FakeSims2.app>
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using CCSaver.Core;

if (args.Length == 2 && args[0] == "dryrun") return DryRun.Run(args[1]);
if (args.Length < 2) { Console.Error.WriteLine("usage: SmokeTest <work-folder> <FakeSims2.app>  |  SmokeTest dryrun <data-folder>"); return 2; }
var work = TreeScanner.Normalize(args[0]);
var fakeApp = TreeScanner.Normalize(args[1]);
if (work.Contains("/Library/Containers/") || work.Contains("/Aspyr/"))
{
    Console.Error.WriteLine("Refusing: the work folder looks like a real game folder.");
    return 2;
}
Directory.CreateDirectory(work);

int failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine($"  {(ok ? "PASS" : "FAIL")}  {what}");
    if (!ok) failures++;
}
void Section(string name) => Console.WriteLine($"\n== {name}");

// ---------------------------------------------------------------- dummy Downloads

const string Mesh = "Euro Porch/europorch_fence_MESH.package";
string[] ExpectedMissing =
{
    Mesh, "Whole Set/1.package", "Whole Set/2.package", "Whole Set/3.package",
    "ünïcode name with spaces.package",
};

string MakeDownloads(string root)
{
    if (Directory.Exists(root)) Directory.Delete(root, true);
    var dl = Path.Combine(root, "Downloads");
    void Put(string rel, byte[] bytes)
    {
        var p = Path.Combine(dl, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, bytes);
    }
    byte[] Rand(int n) => RandomNumberGenerator.GetBytes(n);
    Put(Mesh, Rand(200_000));
    Put("Euro Porch/europorch_fence_recolor_blue.package", Rand(50_000));
    Put("Hair/Long/hair.package", Rand(80_000));
    Put("Hair/Long/hair_recolor.package", Rand(30_000));
    var dupe = Rand(40_000);
    Put("Dupes/a.package", dupe);
    Put("Dupes/a copy.package", dupe);
    Put("Whole Set/1.package", Rand(10_000));
    Put("Whole Set/2.package", Rand(10_001));
    Put("Whole Set/3.package", Rand(10_002));
    Put("changed_bigger.package", Rand(5_000));
    Put("changed_same.package", Rand(5_000));
    Put("touched.package", Rand(6_000));
    Put("ünïcode name with spaces.package", Rand(7_000));
    Put("empty.package", Array.Empty<byte>());
    Put(".DS_Store", Rand(100));
    Directory.CreateSymbolicLink(Path.Combine(dl, "link to Hair"), "Hair");
    // Make dates old so a "touch" is detectable.
    foreach (var f in Directory.EnumerateFiles(dl, "*", SearchOption.AllDirectories))
        File.SetLastWriteTimeUtc(f, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    return dl;
}

// What the game (or the fake game) does to Downloads during play.
string GameActions(string dl) => $"""
    cd '{dl}' || exit 1
    rm -f 'Euro Porch/europorch_fence_MESH.package'
    rm -rf 'Whole Set'
    mv 'Hair/Long/hair.package' 'Hair/Long/hair_renamed.package'
    mkdir -p Moved && mv 'Hair/Long/hair_recolor.package' Moved/
    rm -f 'Dupes/a copy.package'
    printf 'extra' >> changed_bigger.package
    head -c 5000 /dev/urandom > changed_same.package
    touch touched.package
    rm -f 'ünïcode name with spaces.package' .DS_Store
    head -c 1234 /dev/urandom > new.package
    """;

void RunShell(string script)
{
    var p = Process.Start(new ProcessStartInfo("/bin/sh", ["-c", script]))!;
    p.WaitForExit();
}

string Sha(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));

// ---------------------------------------------------------------- 1. clone + verify

Section("1. Clone and verify");
var dl1 = MakeDownloads(Path.Combine(work, "t1"));
var store1 = new Store(Path.Combine(work, "t1", "CCSaverData"));
store1.Protected.Add(dl1);
var clone1 = store1.NewClonePath();
var before = TreeScanner.Scan(dl1);
Cloner.CloneTree(dl1, clone1);
var problems = Cloner.VerifyClone(dl1, clone1, out var files, out var links);
Check(problems.Count == 0, $"clone verified complete ({files} files, {links} link)");
Check(files == 14 && links == 1, "file and link counts right (.DS_Store ignored)");
Check(!TreeScanner.Scan(dl1).Keys.Any(k => k.StartsWith("link to Hair/")), "scanner didn't follow the symlinked folder");
Check(TreeScanner.Scan(dl1).Count == before.Count, "Downloads unchanged by cloning");

// ---------------------------------------------------------------- 2. compare

Section("2. Compare after the game changes Downloads");
RunShell(GameActions(dl1));
var result = Comparer.Compare(clone1, dl1);
var missing = result.Missing.Select(m => m.RelPath).ToHashSet();
Check(missing.SetEquals(ExpectedMissing), "missing = exactly the deleted files: " + string.Join(", ", missing));
Check(result.MovedOrRenamed == 3, $"renamed + moved + deleted duplicate not reported ({result.MovedOrRenamed})");
Check(result.Changed.ToHashSet().SetEquals(new[] { "changed_bigger.package", "changed_same.package" }),
      "changed files listed: " + string.Join(", ", result.Changed));
Check(!result.Changed.Contains("touched.package"), "date-only change ignored");

// ---------------------------------------------------------------- 3. put back

Section("3. Put back (with one conflict)");
var conflictPath = Path.Combine(dl1, "Whole Set/2.package");
Directory.CreateDirectory(Path.GetDirectoryName(conflictPath)!);
File.WriteAllText(conflictPath, "something new the player made");
var conflictHash = Sha(conflictPath);
var outcomes = Restorer.PutBack(clone1, dl1, ExpectedMissing);
foreach (var o in outcomes) Console.WriteLine($"        {o.RelPath}: {o.Message}");
Check(outcomes.Count(o => o.Ok) == 4, "4 files put back");
Check(outcomes.Single(o => o.RelPath == "Whole Set/2.package").Message.StartsWith("Left alone"), "conflict left alone");
Check(Sha(conflictPath) == conflictHash, "existing file NOT overwritten");
Check(ExpectedMissing.Where(r => r != "Whole Set/2.package")
        .All(r => Sha(Path.Combine(dl1, r)) == Sha(Path.Combine(clone1, r))), "restored files match byte for byte");
var again = Comparer.Compare(clone1, dl1);
Check(again.Missing.Count == 0, "re-check finds nothing missing");

// ---------------------------------------------------------------- 4. safety guards

Section("4. Safety guards");
var evil = Restorer.PutBack(clone1, dl1, ["../escaped.package", "Euro Porch/../../escaped2.package"]);
Check(evil.All(o => !o.Ok) && !File.Exists(Path.Combine(work, "t1", "escaped.package")), "paths outside Downloads refused");
bool Refused(Action a) { try { a(); return false; } catch (FriendlyException) { return true; } }
Check(Refused(() => store1.RemoveClone(dl1)), "removing Downloads refused");
Check(Refused(() => store1.RemoveClone(Path.Combine(work, "t1"))), "removing a folder outside Clones refused");
Check(Directory.Exists(dl1), "Downloads still there");
Check(Refused(() => Cloner.CloneTree(dl1, clone1)), "cloning onto an existing clone refused");

// Cross-drive: an APFS disk image as a second volume.
var img = Path.Combine(work, "other.dmg");
var mnt = Path.Combine(work, "othervol");
if (File.Exists(img)) File.Delete(img);
Directory.CreateDirectory(mnt);
RunShell($"hdiutil create -quiet -size 20m -fs APFS -volname CCSTest '{img}' && hdiutil attach -quiet -nobrowse -mountpoint '{mnt}' '{img}'");
try
{
    string? msg = null;
    try { Cloner.CloneTree(dl1, Path.Combine(mnt, "Clones", "x")); } catch (FriendlyException ex) { msg = ex.Message; }
    Check(msg?.Contains("different drive") == true, $"different drive refused: {msg?.Split('\n')[0]}");
}
finally { RunShell($"hdiutil detach -quiet '{mnt}'"); }

store1.RemoveClone(clone1);
Check(!Directory.Exists(clone1) && Directory.Exists(dl1), "own clone removed; Downloads untouched");

// ---------------------------------------------------------------- 5. full flow with the fake game

Section("5. Full flow: Play -> fake launcher -> fake game deletes CC -> quit -> put back");
var dl5 = MakeDownloads(Path.Combine(work, "t5"));
var store5 = new Store(Path.Combine(work, "t5", "CCSaverData"));
Environment.SetEnvironmentVariable("CCSAVER_DOWNLOADS", dl5);
Environment.SetEnvironmentVariable("CCSAVER_GAME_APP", fakeApp);
File.WriteAllText(Path.Combine(fakeApp, "Contents/Resources/actions.sh"), GameActions(dl5));
File.WriteAllText(Path.Combine(fakeApp, "Contents/Resources/playtime.txt"), "4");

Controller NewController(Store s, ScriptedUi ui) => new(ui, s)
{ QuietPeriod = TimeSpan.FromSeconds(3), StartTimeout = TimeSpan.FromSeconds(30), PollInterval = TimeSpan.FromMilliseconds(500) };

var ui5 = new ScriptedUi();
var c5 = NewController(store5, ui5);
Check(await c5.StartupAsync(), "startup OK");
await c5.PlayAsync();
Check(ui5.Statuses.Any(s => s.StartsWith("The Sims 2 is running")), "saw the game running");
Check(ui5.Statuses.Any(s => s.StartsWith("The Sims 2 has closed")), "said the game closed during the quit pause");
Check(ui5.LastList?.Select(m => m.RelPath).ToHashSet().SetEquals(ExpectedMissing) == true,
      "checklist showed exactly the deleted files");
Check(ExpectedMissing.All(r => File.Exists(Path.Combine(dl5, r))), "all put back");
Check(store5.LoadSession() == null && store5.ListClones().Count == 0, "session finished; clone removed automatically");
Check(File.Exists(Path.Combine(dl5, "Hair/Long/hair_renamed.package")) && !File.Exists(Path.Combine(dl5, "Hair/Long/hair.package")),
      "renamed file left as the player had it");

// ---------------------------------------------------------------- 6. game already running

Section("6. Refuses to start while the game is already open");
File.WriteAllText(Path.Combine(fakeApp, "Contents/Resources/actions.sh"), ": nothing");
File.WriteAllText(Path.Combine(fakeApp, "Contents/Resources/playtime.txt"), "8");
GameWatcher.Launch(fakeApp);
await Task.Delay(1500);
var ui6 = new ScriptedUi();
await NewController(store5, ui6).PlayAsync();
Check(ui6.Titles.Contains("The Sims 2 is already open"), "told to quit the game first");
Check(store5.ListClones().Count == 0 && store5.LoadSession() == null, "no clone made, no session started");
while (GameWatcher.IsRunning(fakeApp)) await Task.Delay(500);

// ---------------------------------------------------------------- 7. crash recovery

Section("7. CC Saver crashes while the game runs; next open offers the check");
var dl7 = MakeDownloads(Path.Combine(work, "t7"));
var store7 = new Store(Path.Combine(work, "t7", "CCSaverData"));
Environment.SetEnvironmentVariable("CCSAVER_DOWNLOADS", dl7);
var clone7 = store7.NewClonePath();
Cloner.CloneTree(dl7, clone7);
store7.SaveSession(new Session { DownloadsPath = dl7, ClonePath = clone7, StartedLocal = DateTime.Now, Stage = SessionStage.GameLaunched });
RunShell(GameActions(dl7));   // the game ran; CC Saver was dead
var ui7 = new ScriptedUi();
ui7.Answers["Last game session wasn't checked"] = 0;   // Check Now
Check(await NewController(store7, ui7).StartupAsync(), "startup OK");
Check(ui7.Titles.Contains("Last game session wasn't checked"), "offered the check");
Check(ExpectedMissing.All(r => File.Exists(Path.Combine(dl7, r))), "missing files put back");

// ---------------------------------------------------------------- 8. untick -> kept -> next play

Section("8. Untick a file: clone kept, offered again before next play");
var dl8 = MakeDownloads(Path.Combine(work, "t8"));
var store8 = new Store(Path.Combine(work, "t8", "CCSaverData"));
Environment.SetEnvironmentVariable("CCSAVER_DOWNLOADS", dl8);
var clone8 = store8.NewClonePath();
Cloner.CloneTree(dl8, clone8);
store8.SaveSession(new Session { DownloadsPath = dl8, ClonePath = clone8, StartedLocal = DateTime.Now, Stage = SessionStage.GameLaunched });
RunShell(GameActions(dl8));
var ui8 = new ScriptedUi { Untick = [Mesh] };
ui8.Answers["Last game session wasn't checked"] = 0;
await NewController(store8, ui8).StartupAsync();
Check(!File.Exists(Path.Combine(dl8, Mesh)), "unticked file stays deleted");
Check(store8.LoadSession()?.Stage == SessionStage.Kept && Directory.Exists(clone8), "clone kept");
var ui8b = new ScriptedUi();
ui8b.Answers["Last session's safety copy"] = 1;   // Show Those Files Again
await NewController(store8, ui8b).PlayAsync();
Check(ui8b.LastList?.Select(m => m.RelPath).SequenceEqual([Mesh]) == true, "shown again: only the unticked file");
Check(File.Exists(Path.Combine(dl8, Mesh)) && !Directory.Exists(clone8), "put back on second try; clone removed");

// ---------------------------------------------------------------- 9. stray clones

Section("9. Old clones are only removed when the person says yes");
Directory.CreateDirectory(Path.Combine(store8.ClonesDir, "Downloads 2026-01-01 00.00.00"));
var ui9 = new ScriptedUi();
ui9.Answers["Old safety copies found"] = 1;   // Keep
await NewController(store8, ui9).StartupAsync();
Check(store8.ListClones().Count == 1, "kept when told Keep");
var ui9b = new ScriptedUi();
ui9b.Answers["Old safety copies found"] = 0;  // Remove
await NewController(store8, ui9b).StartupAsync();
Check(store8.ListClones().Count == 0, "removed when told Remove");

// ---------------------------------------------------------------- 10. clone failure blocks launch

Section("10. If the clone fails, the game is not started");
var dl10 = MakeDownloads(Path.Combine(work, "t10"));
Environment.SetEnvironmentVariable("CCSAVER_DOWNLOADS", dl10);
File.WriteAllText(Path.Combine(fakeApp, "Contents/Resources/playtime.txt"), "3");
// Make the clone fail: put a read-only Clones folder in the way.
var store10b = new Store(Path.Combine(work, "t10", "CCSaverData"));
Directory.CreateDirectory(store10b.ClonesDir);
File.SetUnixFileMode(store10b.ClonesDir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
var ui10 = new ScriptedUi();
ui10.Answers["The game wasn't started"] = 1;   // OK (not Try Again)
var c10 = NewController(store10b, ui10);
Check(await c10.StartupAsync(), "startup clone-probe passes (CC Saver's own folder is writable)");
await c10.PlayAsync();
File.SetUnixFileMode(store10b.ClonesDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
Check(ui10.Titles.Contains("The game wasn't started"), "told the game wasn't started");
Console.WriteLine("        message: " + ui10.Messages.LastOrDefault()?.Replace("\n", " "));
Check(!GameWatcher.IsRunning(fakeApp), "fake game not launched");

Console.WriteLine(failures == 0 ? "\nALL PASSED" : $"\n{failures} FAILED");
return failures == 0 ? 0 : 1;

// ---------------------------------------------------------------- scripted front end

sealed class ScriptedUi : IUi
{
    public Dictionary<string, int> Answers { get; } = new();
    public List<string> Titles { get; } = new();
    public List<string> Messages { get; } = new();
    public List<string> Statuses { get; } = new();
    public string[] Untick { get; init; } = [];
    public IReadOnlyList<MissingFile>? LastList { get; private set; }

    public void Status(string text) { lock (Statuses) Statuses.Add(text); }

    public Task<int> Ask(string title, string message, params string[] buttons)
    {
        Titles.Add(title); Messages.Add(message);
        Console.WriteLine($"        [asked] {title}  [{string.Join(" | ", buttons)}]");
        return Task.FromResult(Answers.TryGetValue(title, out var a) ? a : 0);
    }

    public Task<IReadOnlyList<string>> ChooseFilesToPutBack(IReadOnlyList<MissingFile> missing, IReadOnlyList<string> changed)
    {
        LastList = missing;
        Console.WriteLine($"        [checklist] {missing.Count} missing, {changed.Count} changed");
        return Task.FromResult<IReadOnlyList<string>>(missing.Select(m => m.RelPath).Where(r => !Untick.Contains(r)).ToList());
    }

    public Task<string?> PickFolder(string title) => Task.FromResult<string?>(null);
}
