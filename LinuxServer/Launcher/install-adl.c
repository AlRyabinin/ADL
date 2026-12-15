#define _GNU_SOURCE
#include <errno.h>
#include <limits.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

static void show_error(const char *message)
{
    if (access("/usr/bin/zenity", X_OK) == 0) {
        execl("/usr/bin/zenity", "zenity", "--error",
              "--title=Установка ADL Server", "--width=520",
              "--text", message, (char *)NULL);
    }
    fprintf(stderr, "%s\n", message);
}

int main(void)
{
    char executable[PATH_MAX + 1];
    ssize_t length = readlink("/proc/self/exe", executable, PATH_MAX);
    if (length < 0) {
        show_error("Не удалось определить расположение установщика ADL.");
        return 1;
    }
    executable[length] = '\0';

    char *separator = strrchr(executable, '/');
    if (separator == NULL) {
        show_error("Не удалось определить каталог установщика ADL.");
        return 1;
    }
    *separator = '\0';

    char script[PATH_MAX + 1];
    int written = snprintf(script, sizeof(script), "%s/Setup/install-adl-gui.sh", executable);
    if (written < 0 || (size_t)written >= sizeof(script)) {
        show_error("Путь к графическому установщику слишком длинный.");
        return 1;
    }

    if (access(script, R_OK) != 0) {
        show_error("Не найден Setup/install-adl-gui.sh. Убедитесь, что архив ADL полностью распакован.");
        return 1;
    }

    char *const arguments[] = {"/usr/bin/bash", script, NULL};
    execv(arguments[0], arguments);

    char message[1024];
    snprintf(message, sizeof(message), "Не удалось запустить графический установщик: %s", strerror(errno));
    show_error(message);
    return 1;
}
