# План разработки админки T3Code

## Общая информация
- **Язык:** C#
- **Фреймворк:** .NET 10
- **Тип приложения:** Консольное приложение (работает из консоли и как служба Windows)
- **HTTP сервер:** Kestrel
- **Порт по умолчанию:** 7779
- **Хранение настроек:** config.json (рядом с exe)

---

## Шаг 1: Создание проекта

### 1.1 Инициализация проекта .NET 10
- Создать консольное приложение на .NET 10
- Название: `T3CodeAdmin`
- Пакеты:
  - `Microsoft.Extensions.Hosting` (базовый хостинг)
  - `Microsoft.Extensions.Hosting.WindowsServices` (поддержка службы Windows)
  - `Microsoft.Extensions.Configuration.Json` (чтение config.json)
  - `Microsoft.Extensions.Configuration.Binder` (биндинг конфигурации)

### 1.2 Структура проекта
```
T3CodeAdmin/
├── T3CodeAdmin.csproj
├── Program.cs
├── Models/
│   ├── AppConfig.cs
│   └── AuthConfig.cs
├── Services/
│   ├── IProcessManager.cs
│   ├── ProcessManager.cs
│   ├── IAuthService.cs
│   └── AuthService.cs
├── HostedServices/
│   └── WebHostService.cs
├── wwwroot/
│   ├── index.html
│   ├── login.html
│   ├── css/
│   │   └── style.css
│   └── js/
│       ├── auth.js
│       ├── home.js
│       └── settings.js
├── config.json
└── T3CodeAdmin.exe
```

---

## Шаг 2: Конфигурация (config.json)

### 2.1 Структура AppConfig
```json
{
  "Auth": {
    "Username": "admin",
    "PasswordHash": "<SHA256 hash>"
  },
  "Server": {
    "Port": 7779
  },
  "T3Process": {
    "Pid": 0,
    "IsRunning": false
  }
}
```

### 2.2 Классы моделей
- `AppConfig` — корневой класс конфигурации
- `AuthConfig` — настройки авторизации (Username, PasswordHash)
- `ServerConfig` — настройки сервера (Port)
- `T3ProcessConfig` — настройки процесса t3 (Pid, IsRunning)

### 2.3 Сервис работы с конфигурацией
- Загрузка config.json при старте
- Сохранение при изменении настроек
- Создание config.json по умолчанию при отсутствии файла
- Хранение файла в директории exe

---

## Шаг 3: Авторизация

### 3.1 Сервис аутентификации (AuthService)
- Генерация SHA256 хеша пароля
- Сравнение хеша пароля при входе
- Генерация сессии/токена после успешной авторизации
- Хранение сессии в-memory (для простоты)

### 3.2 HTTP middleware для авторизации
- Проверка наличия сессии для всех маршрутов кроме `/login`
- Редирект на страницу логина при отсутствии сессии
- Обработка POST `/login` с проверкой учётных данных

### 3.3 Страница логина (login.html)
- Поля: Username, Password
- Кнопка "Войти"
- Обработка ошибок (неверный логин/пароль)
- Простой минималистичный дизайн

---

## Шаг 4: Основной интерфейс (Home + Settings)

### 4.1 Главная страница (index.html)
- Две вкладки: "Home" и "Settings"
- Кнопка "Exit" для выхода
- Навигация между вкладками через JavaScript
- Скрытие/показ контента вкладок

### 4.2 Вкладка "Home"
- **Кнопка "Старт"**
  - Запуск процесса: `t3 --host 0.0.0.0 --port 65111`
  - Сохранение PID в config.json
  - Обновление статуса на "Running"
  - Отображение stdout/stderr в области логов

- **Кнопка "Стоп"**
  - Остановка процесса по PID из config.json
  - Сброс PID на 0
  - Обновление статуса на "Stopped"
  - Отображение завершения в области логов

- **Кнопка "Обновить"**
  - Запуск процесса: `npm install -g t3@latest`
  - Отображение прогресса/логов установки
  - Блокировка кнопок на время выполнения

- **Область статуса и логов**
  - Текущий статус: "Running" / "Stopped"
  - PID запущенного процесса
  - Лог вывода stdout/stderr
  - Timestamp для каждого события

### 4.3 Вкладка "Settings"
- **Настройки авторизации**
  - Поле "Имя пользователя"
  - Поле "Новый пароль" (опционально, для смены)
  - Кнопка "Сохранить"
  - При сохранении: генерация нового SHA256 хеша и запись в config.json

- **Настройки сервера**
  - Поле "Порт" (по умолчанию 7779)
  - Кнопка "Сохранить"
  - При сохранении: перезапуск HTTP сервера на новом порту

### 4.4 Кнопка "Exit"
- Закрытие приложения
- Остановка всех процессов
- Сохранение config.json

---

## Шаг 5: Управление процессами (ProcessManager)

### 5.1 Запуск процесса
- `Process.Start()` с параметрами:
  - FileName: `t3` (или полный путь)
  - Arguments: `--host 0.0.0.0 --port 65111`
  - RedirectStandardOutput: true
  - RedirectStandardError: true
  - UseShellExecute: false
- Подписка на события `OutputDataReceived` и `ErrorDataReceived`
- Сохранение PID в config.json
- Обновление статуса IsRunning = true

### 5.2 Остановка процесса
- Чтение PID из config.json
- `Process.GetProcessById(pid).Kill()`
- Очистка PID (0)
- Обновление статуса IsRunning = false

### 5.3 Запуск npm команды
- `Process.Start()` с параметрами:
  - FileName: `npm`
  - Arguments: `install -g t3@latest`
  - RedirectStandardOutput: true
  - RedirectStandardError: true
- Отображение логов в UI

---

## Шаг 6: Windows Service

### 6.1 Регистрация как служба Windows
- Использование `Host.CreateDefaultBuilder().UseWindowsService()`
- Команды для регистрации:
  ```powershell
  sc.exe create T3CodeAdmin binPath="D:\path\to\T3CodeAdmin.exe"
  sc.exe start T3CodeAdmin
  ```
- Команды для удаления:
  ```powershell
  sc.exe delete T3CodeAdmin
  ```

### 6.2 Логирование
- Запись логов в файл (сервисный режим)
- Запись логов в консоль (консольный режим)
- Уровень логирования: Information, Warning, Error

---

## Шаг 7: Тестирование и сборка

### 7.1 Сборка
- `dotnet build -c Release`
- `dotnet publish -c Release -o publish`

### 7.2 Тестирование
- Запуск из консоли
- Проверка авторизации
- Проверка вкладки Home (Старт/Стоп/Обновить)
- Проверка вкладки Settings (смена пароля, порта)
- Регистрация как служба Windows
- Проверка работы службы

---

## Проверка соответствия требованиям

| № | Требование | Реализация |
|---|-----------|------------|
| 1 | Приложение консольное | ✅ Console Application |
| 2 | C# .NET 10 | ✅ .NET 10 target framework |
| 3 | Консоль + Windows Service | ✅ Microsoft.Extensions.Hosting.WindowsServices |
| 4 | Порт 7779, страница авторизации | ✅ Kestrel + login.html |
| 5 | Две вкладки + Exit | ✅ index.html с вкладками |
| 6 | Настройки (логин/пароль/порт) в config.json | ✅ AppConfig + config.json |
| 7a | Кнопка "Старт" (t3 --host 0.0.0.0 --port 65111) | ✅ ProcessManager.StartT3() |
| 7b | Кнопка "Стоп" (остановка процесса) | ✅ ProcessManager.StopT3() |
| 7c | Кнопка "Обновить" (npm install -g t3@latest) | ✅ ProcessManager.UpdateT3() |
| - | Пароли в SHA256 | ✅ AuthService.HashPassword() |
| - | PID в config.json | ✅ T3ProcessConfig.Pid |
| - | Статус процесса с детализацией | ✅ Область логов + статус |
