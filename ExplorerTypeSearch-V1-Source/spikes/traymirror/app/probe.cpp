// Throw-away probe: prints the taskbar window tree and rects on THIS machine,
// so the crop rule is based on measured boundaries instead of guesses.
#include <windows.h>
#include <stdio.h>

static void Dump(HWND h, int depth);

static BOOL CALLBACK DumpChild(HWND child, LPARAM depth)
{
    Dump(child, static_cast<int>(depth) + 1);
    return TRUE;
}

static void Dump(HWND h, int depth)
{
    wchar_t cls[256] = {};
    wchar_t text[128] = {};
    GetClassNameW(h, cls, 256);
    GetWindowTextW(h, text, 128);
    RECT r = {};
    GetWindowRect(h, &r);
    printf("%*s%s |%ls| %ld,%ld %ldx%ld vis=%d\n", depth * 2, "", cls, text,
           r.left, r.top, r.right - r.left, r.bottom - r.top,
           IsWindowVisible(h) ? 1 : 0);
    EnumChildWindows(h, DumpChild, depth);
}

static BOOL CALLBACK EachTop(HWND h, LPARAM)
{
    wchar_t cls[256] = {};
    GetClassNameW(h, cls, 256);
    if (wcscmp(cls, L"Shell_TrayWnd") == 0 || wcscmp(cls, L"Shell_SecondaryTrayWnd") == 0)
    {
        printf("=== %ls ===\n", cls);
        Dump(h, 0);
    }
    return TRUE;
}

int wmain()
{
    printf("monitors: %d\n", GetSystemMetrics(SM_CMONITORS));
    EnumWindows(EachTop, 0);
    return 0;
}
