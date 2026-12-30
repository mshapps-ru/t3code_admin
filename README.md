# T3CodeAdmin

T3CodeAdmin — лёгкое Windows-приложение для управления процессом **T3** (генератор кода):
админка по HTTP с веб-интерфейсом, значок в системном трее, логирование в файл и
автозапуск T3 при старте админки.

**Текущий проект находится в папке [`T3CodeAdmin/`](T3CodeAdmin/).**
Файлы в корне репозитория (`Program.cs`, `Models/`, `Services/`, `HostedServices/`,
корневой `T3CodeAdmin.csproj`) — это легаси-версия, она не поддерживается и ломает
сборку из корня (дубли типов). Работайте с вложенным проектом.

## Возможности
- **Системный трей** — значок возле часов: меню «Настройки», «Открыть T3Code Admin», «Открыть T3Code»
  (открывают админку и T3 в дефолтном браузере по портам из `config.json`) / «Выход».
- **HTTP-админка** — собственный минимальный сервер (без ASP.NET Core/Kestrel), статика из `wwwroot`.
- **Аутентификация** — логин/пароль, токен сессии (по умолчанию пользователь `admin`).
- **Управление процессом T3** — запуск/остановка, автозапуск T3 при старте (`T3.AutoStart`).
- **Логи в файл** — рядом с exe (оконного приложения это — основной способ диагностики).
- **`config.json`** — конфигурация загружается при старте, лежит рядом с exe.

## Требования
- Windows 10/11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- `nuget.config` проекта указывает на локальный кэш пакетов
  (`C:/Users/dimm-/.nuget/packages`) — при переносе на другую машину поправьте пути.

## Сборка

Активный проект — `T3CodeAdmin/T3CodeAdmin.csproj`
(`net10.0-windows`, `WinExe`, WinForms для трея).

```powershell
# Debug-сборка
dotnet build T3CodeAdmin/T3CodeAdmin.csproj

# Release-сборка
dotnet build T3CodeAdmin/T3CodeAdmin.csproj -c Release

# Публикация (portable; config.json и wwwroot копируются рядом с exe)
dotnet publish T3CodeAdmin/T3CodeAdmin.csproj -c Release -o ./publish

# Если находитесь внутри папки T3CodeAdmin/
dotnet build
```

> Не запускайте `dotnet build` из корня репозитория — легаси-файлы в корне
> дают ошибки CS0101 (дублирование типов).

## Запуск

```powershell
# Из Debug-сборки
.\T3CodeAdmin\bin\Debug\net10.0-windows\T3CodeAdmin.exe

# Из опубликованной папки
.\publish\T3CodeAdmin.exe
```

- Порт админки по умолчанию: **7779** (`Server.Port` в `config.json`).
- Веб-интерфейс: `http://localhost:7779`.
- Открыть админку или T3 в браузере: пункты меню трея «Открыть T3Code Admin» / «Открыть T3Code» —
  адреса `http://localhost:{порт}` берутся из `config.json` (`Server.Port` и `T3.Port`, по умолчанию 65110).
- Открыть окно настроек трея: `T3CodeAdmin.exe --tray-settings`.
- При выходе из приложения процесс T3 останавливается, чтобы не оставлять сироту.

## Конфигурация (`config.json`)

| Секция | Поле | Описание |
|--------|------|----------|
| `Auth` | `Username`, `PasswordHash` | Учётные данные админки |
| `Server` | `Port` | Порт HTTP-админки (по умолчанию 7779) |
| `T3` | `Port` (по умолчанию 65110), `OpenBrowser` | Порт запуска T3 и автооткрытие браузера при старте T3 |
| `T3.AutoStart` | — | Автозапуск T3 при старте админки |

`config.json` и `wwwroot` должны лежать рядом с исполняемым файлом.

## Документация
- [Архитектура](docs/architecture.md)
- [Установка и деплой](docs/install.md)
- [Конфигурация](docs/configuration.md)
- [API](docs/api.md)
- [Аутентификация](docs/authentication.md)

## Лицензия
MIT — см. LICENSE.