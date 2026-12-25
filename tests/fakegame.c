// Fake "The Sims 2" for testing CC Saver without the real game.
// Built twice into a fake .app: AppBundleExe (the launcher) and Sims2XP_Exe (the game).
//   AppBundleExe: starts Sims2XP_Exe next to it, waits 2 s, exits (like a launcher handing over).
//   Sims2XP_Exe:  runs Contents/Resources/actions.sh (which changes a dummy Downloads),
//                 then stays alive for the seconds in Contents/Resources/playtime.txt.
#include <libgen.h>
#include <mach-o/dyld.h>
#include <spawn.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

extern char **environ;

int main(int argc, char **argv) {
    char exe[4096]; uint32_t size = sizeof exe;
    if (_NSGetExecutablePath(exe, &size) != 0) return 1;
    char dir[4096]; strncpy(dir, dirname(exe), sizeof dir);   // .../Contents/MacOS
    char path[4096];

    if (strstr(argv[0], "AppBundleExe")) {
        snprintf(path, sizeof path, "%s/Sims2XP_Exe", dir);
        pid_t pid; char *args[] = { path, NULL };
        if (posix_spawn(&pid, path, NULL, NULL, args, environ) != 0) return 2;
        sleep(2);
        return 0;
    }

    snprintf(path, sizeof path, "/bin/sh '%s/../Resources/actions.sh'", dir);
    system(path);
    snprintf(path, sizeof path, "%s/../Resources/playtime.txt", dir);
    int seconds = 3;
    FILE *f = fopen(path, "r");
    if (f) { fscanf(f, "%d", &seconds); fclose(f); }
    sleep(seconds);
    return 0;
}
