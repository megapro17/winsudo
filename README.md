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
| `-e`, `--exec` | неинтерактивно, наследует stdio, возвращает exit code (по умолчанию cmd) |
| `--shell MODE` | `auto` (по умолчанию) / `wt` / `powershell` / `pwsh` / `cmd` |
| `--explorer` | скрытый watcher: закрыть все Проводники, открыть SYSTEM-Проводник в текущей папке и вернуть обычный после закрытия всех окон |
| `-h`, `--help` | справка |

`auto`: Windows Terminal → Windows PowerShell → pwsh → cmd. `powershell` — встроенный 5.1,
`pwsh` — PowerShell 7 (если установлен). С командой/`-e` по умолчанию `cmd.exe`;
`--shell powershell|pwsh` переключает `-e` на PowerShell, `--shell wt` с `-e` — ошибка.
`-a` и `-t` взаимоисключающие. Ошибки аргументов — exit code 2; внутренняя ошибка winsudo
в `-e` — exit code 125 (команда сохраняет свой exit code).

Примеры:

```powershell
.\winsudo.ps1                         # auto: WT -> PowerShell -> cmd
.\winsudo.ps1 --shell powershell      # классическое окно Windows PowerShell
.\winsudo.ps1 --shell pwsh             # PowerShell 7 (если установлен)
.\winsudo.ps1 --shell cmd             # окно cmd.exe
.\winsudo.ps1 -t                      # TrustedInstaller
winsudo.exe -e "whoami /all"          # неинтерактивно (cmd)
winsudo.exe -e --shell powershell "whoami /all"
winsudo.exe -e --shell pwsh "whoami /all"
```

## Переменные среды

| Переменная | Значение |
|---|---|
| `WINSUDO_SHELL` | `auto` / `wt` / `powershell` / `pwsh` / `cmd` — выбор оболочки (CLI `--shell` важнее) |
| `WINSUDO_DESKTOP` | имя desktop, на котором создать процесс (`CreateDesktopW` / `CreateProcess` с `lpDesktop`) |

```powershell
$env:WINSUDO_SHELL='cmd'
.\winsudo.ps1
```

В PowerShell именно `$env:WINSUDO_SHELL='wt'`; `set WINSUDO_SHELL=wt` — это cmd-синтаксис и
переменную среды не задаёт.

## Как работает Windows Terminal

`wt.exe` — packaged-app launcher, поэтому синтетический SYSTEM-токен ему самому не назначается.
WT запускается от пользователя с временным bootstrap `%TEMP%\winsudo-wt-*.ps1` (удаляет себя
сам), а bootstrap запускает SYSTEM-shell внутри вкладки WT через тот же ConPTY. Для
`--shell powershell|pwsh|cmd` окно создаётся напрямую.

## Для LLM и автоматизации

Агентам проще один раз скачать `winsudo.exe` (net48) и вызывать без PowerShell/Add-Type:

```bat
winsudo.exe -e "whoami /all"
winsudo.exe -e -t "sc query TrustedInstaller"
```

Или из PowerShell: `powershell -NoProfile -ExecutionPolicy Bypass -File winsudo.ps1 -e "..."`.
Для `-e` лучше уже админская консоль (иначе UAC-хелпер скрыт и stdout может не попасть в
исходную консоль). Коды ошибок самого winsudo: `1..7`, `21..24`; ошибки аргументов — `2`;
внутренняя ошибка winsudo в `-e` — `125`.

## Сборка

Нужен .NET SDK (для `net48` используется пакет `Microsoft.NETFramework.ReferenceAssemblies`).

```powershell
dotnet run --project tools/WinSudo.Build --              # ps1 + net48 exe + net10.0 exe
dotnet run --project tools/WinSudo.Build -- --bundle-only # только winsudo.ps1
```

Структура: `src/Core/*.cs` — общее ядро (C# 5), `src/Program.cs` — exe, `template/` — PS-обёртка,
`tools/WinSudo.Build/` — C#-бандлер. `winsudo.ps1` генерируется бандлером.

## Проводник (`explorer.exe`)

`winsudo -e "start explorer.exe C:\Windows"` создаёт процесс, но окно папки обслуживает
существующий пользовательский shell/COM-фабрика (`explorer.exe /factory,{...} -Embedding`).
Проверено в VM: даже при запуске из-под SYSTEM-токена новый factory-процесс получает обычный
пользовательский токен (`Администратор`), поэтому окно Проводника работает без all-access прав
(например, на `C:\System Volume Information` может быть «Отказано в доступе»). Запуск на
отдельном desktop через `WINSUDO_DESKTOP` + `CreateDesktopW`/`SwitchDesktop` тоже проверялся:
desktop создаётся и переключается, но factory-процесс Проводника всё равно наследует
пользовательский токен, пока жив пользовательский shell.

Для GUI-доступа к защищённым файлам запускайте отдельное приложение через winsudo
(`7zFM.exe`, `notepad.exe`, Total Commander и т.п.). Чтобы получить именно Проводник под
SYSTEM, нужен запуск без существующего пользовательского shell / в отдельной сессии (в VM).
