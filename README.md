# winsudo

Порт [anzz1/winsudo](https://github.com/anzz1/winsudo) на C# + PowerShell 5.1: запуск консоли
с токеном `SYSTEM` / `TrustedInstaller` / all-access (все документированные привилегии и
well-known группы). Windows 10/11, без установки .NET SDK и без внешних модулей.

## Быстрый запуск

```powershell
irm https://raw.githubusercontent.com/megapro17/winsudo/master/winsudo.ps1 | iex
```

Через `Win+R` (Win+R не знает `irm`):

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "irm https://raw.githubusercontent.com/megapro17/winsudo/master/winsudo.ps1 | iex"
```

## Аргументы

| Аргумент | Действие |
|---|---|
| `-a`, `--admin` | elevated Administrator вместо SYSTEM |
| `-t`, `--trustedinstaller` | TrustedInstaller |
| `-k`, `--notoken` | без all-access токена (обычный SYSTEM) |
| `-p`, `--nopriv` | не включать все привилегии |
| `-e`, `--exec` | неинтерактивно: `cmd.exe /d /s /c`, наследует stdio, возвращает exit code |
| `--ps`, `--powershell` | принудительно классическое окно Windows PowerShell |
| `-h`, `--help` | справка |

Интерактивно по умолчанию: **auto** — Windows Terminal (`wt.exe`), если найден, иначе
Windows PowerShell, иначе `cmd.exe`. С командой или `-e` используется `cmd.exe`.

Примеры:

```powershell
.\winsudo.ps1                    # auto: WT -> PowerShell -> cmd
.\winsudo.ps1 --ps               # классическое окно Windows PowerShell
.\winsudo.ps1 -t                 # TrustedInstaller
winsudo.exe -e "whoami /all"     # неинтерактивно, вывод и exit code
winsudo.exe -e -a "whoami /user"
```

## Переменные среды

| Переменная | Значение |
|---|---|
| `WINSUDO_SHELL` | `wt` / `powershell` / `cmd` — принудительный выбор интерактивной оболочки |

```powershell
$env:WINSUDO_SHELL='cmd'
.\winsudo.ps1
```

В PowerShell именно `$env:WINSUDO_SHELL='wt'`; `set WINSUDO_SHELL=wt` — это cmd-синтаксис и
переменную среды не задаёт.

## Для LLM и автоматизации

Агентам проще один раз скачать `winsudo.exe` (net48) и вызывать без PowerShell/Add-Type:

```bat
winsudo.exe -e "whoami /all"
winsudo.exe -e -t "sc query TrustedInstaller"
```

Или из PowerShell: `powershell -NoProfile -ExecutionPolicy Bypass -File winsudo.ps1 -e "..."`.
Для `-e` лучше уже админская консоль (иначе UAC-хелпер скрыт и stdout может не попасть в
исходную консоль). Коды ошибок самого winsudo: `1..7`, `21..24`.

## Сборка

Нужен .NET SDK (для `net48` используется пакет `Microsoft.NETFramework.ReferenceAssemblies`).

```powershell
dotnet run --project tools/WinSudo.Build --              # ps1 + net48 exe + net10.0 exe
dotnet run --project tools/WinSudo.Build -- --bundle-only # только winsudo.ps1
```

Структура: `src/Core/*.cs` — общее ядро (C# 5), `src/Program.cs` — exe, `template/` — PS-обёртка,
`tools/WinSudo.Build/` — C#-бандлер. `winsudo.ps1` генерируется бандлером.

## Проверено

- Windows 10 LTSC (dockurr/windows): ps1 и exe `-e` → SYSTEM `S-1-5-18`, привилегии и группы
  all-access, exit code 42/7, флаги `-a`, `-k`, `-t`.
- Windows 11 Pro: 35 включённых привилегий у all-access токена, `-e`, `-a`, `--ps`.
