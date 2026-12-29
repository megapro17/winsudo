# winsudo (C# + PowerShell 5.1 port)

Порт идеи [anzz1/winsudo](https://github.com/anzz1/winsudo): запуск `cmd.exe` с токеном
SYSTEM / TrustedInstaller / «all-access» (все документированные привилегии и well-known группы).

## Быстрый запуск

В PowerShell (скачает и выполнит скрипт; при необходимости покажет UAC):

```powershell
irm https://raw.githubusercontent.com/megapro17/winsudo/master/winsudo.ps1 | iex
```

Через `Win+R` (Win+R не знает `irm`, поэтому запускаем PowerShell явно):

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "irm https://raw.githubusercontent.com/megapro17/winsudo/master/winsudo.ps1 | iex"
```

После UAC откроется новая консоль с токеном SYSTEM/all-access: Windows Terminal, если найден,
иначе Windows PowerShell / `cmd.exe`. Для классического окна PowerShell добавь `--ps`.

## Что в проекте

- `src/Core/*.cs` — общее ядро: P/Invoke (`Native.cs`), работа с токенами и `ZwCreateToken`
  (`Token.cs`), запуск процесса и `NtSetInformationProcess` (`Spawn.cs`), фасад (`Elevator.cs`).
  Код в стиле C# 5, чтобы его мог скомпилировать встроенный в Windows PowerShell 5.1 `Add-Type`.
- `src/Program.cs` — консольная точка входа для обычного exe (плюс самоподъём через UAC).
- `template/winsudo.template.ps1` — обёртка PowerShell: разбор аргументов, UAC-перезапуск
  того же файла без temp/сжатия (а в режиме вставки/`iex` — через временный несжатый .ps1 с
  `FILE_ATTRIBUTE_TEMPORARY` + `FILE_FLAG_DELETE_ON_CLOSE`), `Add-Type` и вызов ядра.
- `winsudo.ps1` — сгенерированный однофайловый скрипт (его можно вставлять в PowerShell).
- `tools/WinSudo.Build/` — C#-бандлер и оркестратор сборки (без Python/PowerShell-скриптов):
  собирает `winsudo.ps1` и вызывает `dotnet build` для обоих exe.
- `winsudo.csproj` — мультитаргет `net48;net10.0`, `LangVersion=5`.

## Сборка

```powershell
dotnet run --project tools/WinSudo.Build --                 # все три цели
dotnet run --project tools/WinSudo.Build -- --bundle-only    # только winsudo.ps1
```

Результаты:

- `winsudo.ps1` — Windows PowerShell 5.1 (.NET Framework 4.x, встроенный в Windows 10/11).
- `bin\Release\net48\winsudo.exe` — .NET Framework 4.8 (есть в Windows 10/11 из коробки).
- `bin\Release\net10.0\winsudo.exe` — современный .NET 10 (нужен runtime .NET 10).
  Для одного файла: `dotnet publish -c Release -f net10.0 -r win-x64 --self-contained true -p:PublishSingleFile=true`.

Для сборки `net48` на машине без .NET Framework 4.8 Developer Pack подключён NuGet-пакет
`Microsoft.NETFramework.ReferenceAssemblies` (нужен только при сборке, не в рантайме).

## Использование

```powershell
.\winsudo.ps1                  # SYSTEM + all-access token, открывает новое окно cmd
.\winsudo.ps1 -a               # обычный elevated Administrator
.\winsudo.ps1 -t               # TrustedInstaller
.\winsudo.ps1 -k               # без all-access token (просто SYSTEM)
.\winsudo.ps1 -p               # не включать все привилегии
.\winsudo.ps1 whoami /all      # выполнить команду в новом окне (/k)
```

Скрипт не оставляет файлов на диске. Если он запущен из файла (`.\winsudo.ps1`), при UAC
перезапускается этот же файл с аргументами через UTF-16 командную строку — без temp-файла,
без base64 и без сжатия. Если скрипт вставлен в консоль (`irm ... | iex`), создаётся временный
несжатый `.ps1` с `FILE_ATTRIBUTE_TEMPORARY` и `FILE_FLAG_DELETE_ON_CLOSE`, который удаляется
при закрытии handle. Под админом temp-файл не создаётся вообще.
Язык системы не важен: используются SID (`S-1-5-18`, `S-1-5-32-544`, ...), имена процессов
(`lsass.exe`, ...), `%ComSpec%`; локализованные названия групп/учёток не парсятся.

## Стадии ошибок

`1` — не удалось включить SeDebug/SeImpersonate, `2` — не найден SYSTEM-токен,
`3` — ImpersonateLoggedOnUser, `4` — не удалось получить итоговый токен,
`5` — DuplicateTokenEx, `6` — CreateProcessW, `7` — NtSetInformationProcess,
`21..24` — внутренние шаги ZwCreateToken.

## Выбор оболочки

Без аргументов (интерактивное окно): по умолчанию Windows Terminal (`wt.exe`), если найден,
иначе Windows PowerShell (`powershell.exe`), иначе `cmd.exe`. Аргумент `--ps` / `--powershell`
включает старый вариант — классическое окно Windows PowerShell без Windows Terminal.
Переменная `WINSUDO_SHELL=wt|powershell|cmd` тоже работает (в PowerShell задавать через
`$env:WINSUDO_SHELL='wt'`, а не через cmd-шный `set`).
С командой или `-e` используется прежний `cmd.exe` (старый вариант запуска сохранён).

Важно: Windows Terminal — это GUI-хост/лаунчер, а не shell; при передаче ему SYSTEM-токена
возможна передача в уже запущенный `WindowsTerminal.exe` с обычным токеном. Если нужен
гарантированный all-access токен — используйте `WINSUDO_SHELL=powershell` или `cmd`.

## Для LLM и автоматизации

Агентам проще один раз скачать `winsudo.exe` (.NET Framework 4.8 — есть в Windows 10/11)
и вызывать без PowerShell/Add-Type:

```bat
winsudo.exe -e "whoami /all"
winsudo.exe -e -t "sc query TrustedInstaller"
```

- `-e` / `--exec` — неинтерактивный режим: команда идёт в `cmd.exe /d /s /c`, наследует
  stdin/stdout/stderr, скрипт ждёт завершения и возвращает exit code команды.
- Без `-e` поведение прежнее: открывается интерактивное окно выбранной оболочки.
- Exit code при ошибке самого winsudo: `1`..`7`/`21`..`24` (стадии выше).
- Флаги: `-a` админ, `-t` TrustedInstaller, `-k` без all-access, `-p` без привилегий.
- PowerShell-вариант для агента: `powershell -NoProfile -ExecutionPolicy Bypass -File winsudo.ps1 -e "..."`.
  Для `-e` лучше запускать из уже админской консоли (иначе UAC-подъём откроет скрытый
  helper и stdout может не попасть в исходную консоль).
- Для GUI/интерактивного запуска: `wt` → `powershell` → `cmd`; переопределение:
  `set WINSUDO_SHELL=cmd`.

## Проверено в Windows

- **Windows 10 LTSC (dockurr/windows, KVM)**: `winsudo.ps1 -e` и `winsudo.exe -e` от
  администратора создают токен `NT AUTHORITY\SYSTEM` (`S-1-5-18`) с `SeCreateTokenPrivilege`,
  `SeTcbPrivilege`, `SeDelegateSessionUserImpersonatePrivilege`, `TrustedInstaller` и
  `Backup Operators`; exit code команды 42/7 пробрасывается; `-a`, `-k`, `-t` работают.
- **Windows 11 Pro (QEMU/SSH)**: то же самое; у all-access токена 35 включённых привилегий;
  `-e` возвращает 0/7/42, `-a` работает.
