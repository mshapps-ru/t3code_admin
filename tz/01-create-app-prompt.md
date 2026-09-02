====
USER RULES

The following additional rules are provided by the user as markdown
files (architecture, coding standards, etc.). Follow them as hard
constraints where possible, unless they conflict with higher-priority
safety or tool-usage instructions.

# Rule files:
- AGENTS.md

# Rules from AGENTS.md:
# VibeSetup UI — Agent Guide

## Browser Work: Delegate to Subagent (default)

**Default rule — delegate to `browser-checker`.** All browser work (navigation, screenshots, DOM inspection, console logs, network requests, performance tracing) should be delegated to the `browser-checker` subagent via the `subagent` tool. This keeps the tool set, reporting format and console/network checks consistent across the project.

**Exception — explicit user override.** If the user **explicitly** asks you to do browser work yourself ("ты сам проверь", "без субагентов", "напрямую", "лично посмотри", "сделай сам" и т. п.), you may call `chrome_devtools_*` tools directly. This exception applies **only** when the request is unambiguous; when in doubt, delegate. When working directly, remember you only see the browser state visible to your own tools — call `list_pages` first if you need to know what is open.

```typescript
// ✅ Default — delegate to subagent
subagent({
  agent: "browser-checker",
  task: "Navigate to http://localhost:7779 and take a screenshot"
})

// ✅ Override — only when user explicitly asked you to do it yourself
//   (e.g. "посмотри сам в браузере", "без субагентов")
chrome_devtools_list_pages({})
chrome_devtools_take_screenshot({})
```

## Subagents

Project-local subagents (stored in `.pi/agents/`). Call with `@<name> <message>`.

| Subagent | Invoke | When to use |
|----------|--------|-------------|
| `browser-checker` | `@browser-checker проверь страницу` | **All browser work (by default)** — navigation, screenshots, console logs, DOM inspection, network analysis. Delegate to this subagent. Direct `chrome_devtools_*` calls are allowed only when the user explicitly asks you to do browser work yourself. |
| `docs-maintainer` | `@docs-maintainer обнови docs` | **After any code changes** — compares code with `docs/` and updates affected doc files. Use with a description of what changed, or without one to auto-detect drift. |

### browser-checker workflow

```text
User: проверь как выглядит публичная страница
Agent: subagent({ agent: "browser-checker", task: "Navigate to http://localhost:7779, take screenshot of public page" })
Subagent: opens browser → takes screenshot → checks console → reports findings
```

### docs-maintainer workflow

```text
User: добавил новый эндпоинт POST /api/users/import
Agent: <implements the endpoint>
User: @docs-maintainer обнови docs
Subagent: reads new code → updates docs/areas/backend-api-structure.md → lists changes
```

Without a description the subagent reads the code itself and compares it with existing docs.

## Common Issues



====

ДАТA: 2026-09-02

ПРОМТ ПОЛЬЗОВАТЕЛЯ:
Давай сделаем план разработки проекта админки для T3Code, которая запускается в качестве службы Windows и должно уметь:
1) Приложение консольное
2) Код пишем на c# на .NET 10
3) Приложение должно работать как из консоли так и работать в качестве службы Windows.
4) Приложение слушает порт 7779 и при входе на порт 7779 по http появляется страница авторизации с именем пользователя и паролем
5) После авторизации появляется страница с двумя вкладками "Home" и "Settings". Также должна быть кнопка "Exit" для выхода из админки управления T3Code
6) На вкладке "Settings" должны быть настройки:
- имя пользователя и пароль для входа в админку
- порт который слушает приложение, по умолчанию порт 7779
Все настройки приложения храним в файле config.json который лежит в каталоге рядом с exe файком
7) На вкладке "Home" присутствуют:
а) кнопка "Старт", при клике на которую запускается команда "t3 --host 0.0.0.0 --port 65111"
б) кнопка "Стоп", при клике на которую необходимо остановить процесс запущенный в пункте а
в) кнопка "Обновить", при клике на которую запускается команда "npm install -g t3@latest"

8) Задавай по одному вопросу при необходимости если есть вопросы по реализации, жди ответа от меня, желательно со списком ответов чтобы я выбрал
9) Сделай ToDо лист чтобы потом идти по плану при реализации
10) Сохрани подробный план с конкретными шагами без обрезания в файл tz/01-create-app.md только после того как у меня все ответы на вопросы получишь.
11) Не приступай к доработкам пока я план не посмотрю
12) Проверь что каждый пункт текущего промта есть в плане доработок
13) Этот промт сохрани без обрезания и перевода в файл tz/01-create-app-prompt.md
14) Согласованный ToDо лист сохрани в файл tz/01-create-app-todo.md
15) После завершения подготовки плана всех работ, выведи в чат содержимое файлов tz/01-create-app.md, tz/01-create-app-todo.md и tz/01-create-app-prompt.md
16) Напиши в чате по русски фразу "Всё готово, жду дальнейших указаний"

ОТВЕТЫ ПОЛЬЗОВАТЕЛЯ:
1. Как хранить пароли в config.json — открытым текстом или использовать хеширование (например, SHA256)?
   Ответ: Хеширование (безопаснее) - пароль хранится в виде хеша SHA256, при входе сравниваются хеши

2. Как останавливать запущенный процесс t3 — по имени процесса (t3.exe) или сохранять PID в файл и останавливать по PID?
   Ответ: Сохранять PID в файле config.json

3. Нужно ли отображать статус запуска/остановки процесса t3 (например, лог вывода, статус 'Running'/'Stopped')?
   Ответ: Да, с детализацией - показывать статус Running/Stopped, выводить stdout/stderr в отдельной области

4. Нужна ли поддержка нескольких пользователей (многопользовательский режим) или только один администратор?
   Ответ: Один администратор - одна пара логин/пароль для всей админки
