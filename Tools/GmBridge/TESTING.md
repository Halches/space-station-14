# Проверка инструментов Vanilla — 06.12.2026

Проверены локальные модули инструментов из коммита `1e8ba9090d7e66f9a7b2b84aab54011cb9f2ac99` на базе Vanilla `d9a25037a70223dab98e08d3d9126458415c751a`.

## Результаты

| Набор | Всего | Пройдено | Ошибок | Пропущено |
|---|---:|---:|---:|---:|
| Ядро GM API (NUnit) | 72 | 72 | 0 | 0 |
| Ядро StationAiBridge (NUnit) | 17 | 17 | 0 | 0 |
| Справочник Vanilla (Python) | 2 | 2 | 0 | 0 |
| MCP (Python) | 28 | 26 | 0 | 2 |
| Сценарии (Python) | 98 | 98 | 0 | 0 |
| **Итого** | **217** | **215** | **0** | **2** |

Оба собственных теста справочника Vanilla прошли. Проверены соответствие индекса Vanilla-базе, отсутствие Goob-карточек, поиск runtime-прототипа и перестроение SQLite при открытом соединении чтения.

Два теста MCP штатно пропущены с причиной `No verified Vanilla recipe executor`:

- `test_recipe_refuses_context_change_between_preflight_and_executor` — смена контекста между предварительной проверкой и исполнителем рецепта.
- `test_two_instances_cannot_execute_the_same_recipe_concurrently` — запрет одновременного исполнения одного рецепта двумя экземплярами.

Для Vanilla пока нет проверенного исполнителя игровых рецептов, а `recipes.json` пуст. Эти два пропуска не подтверждают работу соответствующих сценариев.

## Повторение проверки

Из корня репозитория в PowerShell, после установки зависимостей:

```powershell
dotnet test Tools/GmBridge/Tests/GmBridge.Tests.csproj -c Release --no-restore
dotnet test Tools/StationAiBridge/Tests/StationAiBridge.Tests.csproj -c Release --no-restore
$python = '.\.artifacts\gm-mcp-venv\Scripts\python.exe'
& $python -X utf8 -m unittest discover -v -s Tools/GmBridge/Knowledge -p 'test_*.py'
& $python -X utf8 -m unittest discover -v -s Tools/GmBridge/Mcp/tests -p 'test_*.py'
& $python -X utf8 -m unittest discover -v -s Tools/GmBridge/Scenarios -p 'test_*.py'
```

Для тестов справочника нужны локальные `bin/GmKnowledge/gm.sqlite3` и `gm.report.json`, построенные из исходников и включённых снимков команд/прототипов по [инструкции подготовки](README.md#подготовка). В этом прогоне база уже была подготовлена; восстановление архивных материалов не потребовалось.

## Границы проверки

Игровой сервер и клиент в этом прогоне не запускались. Результат относится к автоматическим тестам инструментов; он не подтверждает свежую игровую проверку или прохождение CI. Игровые свидетельства и карточки Goob к Vanilla не переносятся.

Журналы тестов, SQLite, содержимое `bin` и архивные материалы остаются локальными и в GitHub не включены.
