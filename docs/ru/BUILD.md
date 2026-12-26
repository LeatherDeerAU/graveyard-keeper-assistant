# Сборка и проверка

[English](../BUILD.md) · **Русский**

Все команды выполняй из корня проекта. [Первый PR](../../CONTRIBUTING.ru.md) · [Карта тестов](#карта-тестов) · [Проверка UI](#сравнение-интерфейса-по-изменённым-файлам) · [Выпуск ZIP](RELEASE.md)

Обычная сборка для разработки использует `KeeperLoader.dll` и отдельный runtime. Перед установкой вынеси релизную `KeeperAssistant.dll` из `plugins`. Для проверки без установки используй `--check-only` (Windows `-CheckOnly`).

## Быстрая проверка без игры

Нужны .NET 10 SDK и Python 3.12+ с venv и pip. В Windows замени `python3` на `py -3`.

```sh
python3 scripts/keeper.py check --suite ResourceGoalTests
python3 scripts/keeper.py check
```

Первая команда запускает один набор, вторая повторяет [CI](../../.github/workflows/check.yml) для PR и push. В первый раз понадобятся Newtonsoft.Json и Pillow. Для локальных зависимостей задай `KEEPER_DOTNET` и `KEEPER_JSON_PATH`. При добавлении файлов C# обнови [Sources.props](../../Sources.props), а для тестов ещё и таблицу ниже. Загрузчик и runtime используют C# 5.

## Стандартная проверка

Установи [игру и BepInEx](INSTALL.md). Укажи в `KEEPER_GAME_ROOT` папку игры. Команды ниже оставляют установку без изменений. Результаты ищи в `builds/`. Тестам с игровым каталогом нужен [свежий экспорт](DATA.md#экспорт-json) или запуск стенда с `--single --export`.

### macOS

```sh
export KEEPER_GAME_ROOT="$HOME/Library/Application Support/Steam/steamapps/common/Graveyard Keeper"
python3 scripts/macos/Build-macos.py --check-only --loader --test
python3 scripts/macos/Build-macos.py --check-only --ui-review
```

Для отдельного каталога добавь к первой сборке `--catalog /path/to/recipes.json`. Для SDK вне PATH передай обеим сборкам `--dotnet /path/to/dotnet`.

### Windows

Нужны PowerShell 5.1 или 7 и компилятор .NET Framework. Если Steam находит единственную установку, переменную можно опустить.

```powershell
$env:KEEPER_GAME_ROOT = Read-Host 'Папка с Graveyard Keeper.exe'
$build = ./scripts/windows/Build.ps1 -CheckOnly -Loader -PassThru
./scripts/windows/Build.ps1 -CheckOnly -UiReview
./scripts/windows/Test-Planner.ps1 -RuntimePath $build.path -RequireCatalog
```

Для быстрой проверки без каталога опусти `-RequireCatalog`. В `-RuntimePath` передавай обычный runtime. Тесты контракта должны проверить именно его.

### IDE и установка из исходников

Открой `KeeperAssistant.sln` или выполни `dotnet build KeeperAssistant.sln --disable-build-servers -m:1`. Для нестандартного каталога игровых библиотек добавь `-p:KeeperManagedRoot=/path/to/Managed`. Сборка решения сама по себе не запускает тесты и не устанавливает мод.

Закрой игру перед первой установкой и при изменениях в `src/Host`. После проверки используй команды своей ОС.

| Действие | macOS | Windows |
|---|---|---|
| Установить загрузчик и runtime | `python3 scripts/macos/Build-macos.py --loader --test` | `./scripts/windows/Build.ps1 -Loader` |
| Обновить только runtime | `python3 scripts/macos/Build-macos.py --test` | `./scripts/windows/Build.ps1` |

На Mac разработчик может запустить установленный мод через `sh scripts/macos/Launch-macos.sh`. Для автоматических проверок используй только [фоновую копию игры](../../tools/ui-review/README.ru.md#фоновая-съёмка-на-macos). В Windows доступны `Start-Watch.ps1`, `Check-Reload.ps1` и `Stop-Watch.ps1` из `scripts/windows/`. Watcher устанавливает изменения. Вернись в игру для принятия обновления.

## Сравнение интерфейса по изменённым файлам

Посмотри план без запуска игры. Выполни `./keeper-qa --changed --plan` на macOS или `./tools/ui-review/capture.ps1 --changed --plan` на Windows. В [руководстве стенда](../../tools/ui-review/README.ru.md) есть пример, подготовка копий сохранений, съёмка и разбор отчёта.

## Карта тестов

Найди набор по задаче и запусти его с `--suite`. Только `ContractTests` требует собранной DLL и платформенной команды выше. Для полной проверки `PlannerTests`, `QuestHelpTests`, `RecipeTests` и `OptimizationTests` нужен каталог игры.

| Набор | Область |
|---|---|
| `LanguagePackTests` | Переводы и подстановки |
| `BudgetReplayTests` | Повтор расчёта по числовым примерам |
| `ResourceGoalTests` | Цели, смета, зоны и источники |
| `AgentCraftClientTests` | Подключение Agent, условия заказа, состояние и продолжение |
| `PlannerTests` | Расчёт планов и зависимостей |
| `LegacyPlanningTests` | Совместимость старых планов |
| `CarriedInventoryTests` | Рюкзак, сумки и дубли предметов |
| `RecipeTests` | Рецепты, качества, выход и способы |
| `ItemLabelsTests` | Названия, язык и смена мира |
| `ItemSalesTests` | Цена партии, касса и выбор покупателя |
| `GuideTests` | Маршруты журнала и подготовка |
| `QuestHelpTests` | Требования, стадии заданий и реликвии |
| `QuestCatalogTests` | Реплики, темы и пары персонаж–задание |
| `QuestDesignReviewTests` | Изоляция данных при сравнении UI |
| `NpcNavigationTests` | Расписание и метки персонажей |
| `StateTests` | Миграция и безопасная запись документов |
| `SessionTests` | Смена миров, команды и восстановление |
| `DisplayTests` | Масштаб, положение и границы окна |
| `OverlayInputTests` | Захват мыши, фокус и отпускание |
| `PopupTests` | Меню, выбор и закрытие |
| `QuantitySliderTests` | Выбор количества и перетаскивание |
| `StorageTitleEditorTests` | Имя сундука, фокус и перепривязка |
| `StorageWorldMarkerTests` | Метка конкретного ящика и количество |
| `WorldObjectHitTestTests` | Наведение, маски и проекция |
| `WorldObjectLabelTests` | Подписи F7 и порядок отрисовки |
| `WorldObjectRegistryTests` | Реестр объектов и кеш названий |
| `WorldObjectInspectorTests` | Приоритет наведения и перекрытие UI |
| `OptimizationTests` | Индексы, копии DTO, экспорт и повторы записи |
| `DiagnosticsTests` | Диагностика, лимиты и архивы |
| `LoaderLifecycleTests` | Загрузка кандидата, отказ и таймаут |
| `RuntimeLifecycleTests` | Изоляция сбоев и восстановление |
| `ContractTests` | Reflection, указатель и SHA-256 |

## Измерения

- **Обходы ящиков на Windows.** `./docs/engineering/probe/Compare-GoalRow.ps1` сравнивает рабочие исходники с `HEAD`. Другую ревизию можно указать через `-Baseline`. Нужны установленные игровые DLL. Для десяти ящиков проверь 20 единиц древесины всего, 10 в зоне и 10 источников. После оптимизации было 20 посещений вместо 50.
- **Сложность кода.** `pwsh -NoProfile -File docs/engineering/metrics/Measure.ps1 -Baseline HEAD -Output .cache/metrics -Details` сравнивает код из `Sources.props` с выбранной ревизией. Нужны Git и PowerShell 7.2+ с Roslyn. Смотри `comparison.csv` и оба JSON. Синтаксические метрики помогают выбрать место для ревью, связи через reflection могут отсутствовать.
- **Время и память.** Используй [стенд на готовом JSON](DATA.md#измерения).

## Обновление HTML

Обновляй маршруты [на русском](USER_FLOWS.md) и [на английском](../USER_FLOWS.md) вместе. Обе версии используют одни исходные снимки. Сохраняй заголовки, по ним работают ссылки и [карта экранов](../../tools/ui-review/capture/screen-map.json). При замене изображения обнови одноимённую миниатюру в `docs/product/previews/`, если она есть.

```sh
npm install --prefix docs/tooling
npx --prefix docs/tooling playwright install chromium
node docs/tooling/build.cjs
node docs/tooling/check.cjs
```

Первые две команды нужны при подготовке окружения. Для готового браузера задай `DOCS_BROWSER`. Открой [атлас](../product/index.ru.html) локально. У [галереи Nexus](../../tools/nexus-gallery/README.ru.md) свой генератор. Личные отчёты, архивы и копии сейвов оставляй в `review/`.
