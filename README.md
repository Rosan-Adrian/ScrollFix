# ScrollFix

Stops a worn mouse wheel from jumping the wrong way.

When a wheel encoder gets dirty or worn, scrolling down sometimes sends a stray "up" step (or the other way round). ScrollFix sits in the tray and drops that single wrong-way step when it comes right after steps in the other direction. A real change of direction still gets through: after a short pause, or as soon as the new direction keeps coming.

Made for a SteelSeries Aerox 3 Wireless, but it works with any mouse on Windows.

## Use

1. Download `ScrollFix.exe` from [Releases](../../releases) and run it. Nothing to install.
2. Tick **Pornește cu Windows** (start with Windows) if you want it always on.
3. Closing the window keeps it running in the tray. Right-click the tray icon to turn it off or exit.

Settings:

- **Fereastră (ms)** (window): a wrong-way step closer than this to the previous step is treated as a jump. Default 200. Raise it if jumps still get through; lower it if changing direction feels slow.
- **Pași inverși pt. schimbare** (reverse steps for a change): how many wrong-way steps in a row count as a real change of direction. Default 2.

The window shows how many jumps were blocked since start. Settings are kept in `%APPDATA%\ScrollFix\settings.ini`.

This is a workaround. Cleaning the wheel encoder (compressed air, isopropyl alcohol) or replacing it fixes the cause.

## Build

Run `build.cmd`. It uses the C# compiler that ships with Windows (.NET Framework 4), so there is nothing to install.

## How it works

A low-level mouse hook (`WH_MOUSE_LL`) sees each wheel step before applications do and swallows the ones the filter rejects. Only vertical wheel steps from the physical mouse are looked at; everything else passes through untouched. The program does not read or store anything else.

---

# ScrollFix (română)

Oprește rotița uzată a mouse-ului să sară în sens invers.

Când derulezi într-o direcție, ScrollFix aruncă pasul singuratic în sens invers venit imediat după. Schimbarea reală de direcție trece: după o mică pauză sau când noua direcție continuă.

Descarci `ScrollFix.exe` din [Releases](../../releases) și îl pornești. Bifează **Pornește cu Windows** ca să meargă mereu. Dacă tot mai sare, crește „Fereastră (ms)” la 300.

## License

MIT
