# Карта кода

[English](../ARCHITECTURE.md) · **Русский**

[Сборка](BUILD.md) · [Карта тестов](BUILD.md#карта-тестов) · [Кеши и экспорт](DATA.md) · [Интерфейс](UI_GUIDE.md)

`KeeperLoader` живёт весь сеанс BepInEx. Он загружает сменяемую DLL с `AssistantRuntime`. Игровые адаптеры читают мир на потоке Unity. Сессия соединяет снимок с планами текущего мира. Панели рисуют результат и отправляют команды обратно в сессию.

## Где искать функцию

Пути от [src/](../../src). Найди владельца правила, затем проверь переход к следующему компоненту.

| Задача | Путь по коду |
|---|---|
| Обновление DLL, F9 | [Host/KeeperLoader](../../src/Host/KeeperLoader.cs) → [Runtime/KeeperAssistant](../../src/Runtime/KeeperAssistant.cs) → [AssistantRuntime](../../src/Runtime/AssistantRuntime.cs) |
| Рюкзак, станки и хранилища | [Game/GameSnapshotReader](../../src/Game/GameSnapshotReader.cs), [WorldInventoryReader](../../src/Game/WorldInventoryReader.cs) → [Core/SnapshotInventory](../../src/Core/SnapshotInventory.cs) → [InventoryPanel](../../src/Features/Inventory/InventoryPanel.cs) |
| Названия и метки ящиков | [Game/StorageTitleEditor](../../src/Game/StorageTitleEditor.cs), `AssistantSession.RenameStorage`, [UI/StorageWorldMarker](../../src/UI/StorageWorldMarker.cs), `StorageMarkerPickup` |
| Рецепты, качества и цепочки | [Game/RecipeCatalogReader](../../src/Game/RecipeCatalogReader.cs) → [Features/Recipes](../../src/Features/Recipes), классы `RecipeIndex`, `RecipeChain`, `RecipeApplications` и `RecipesPanel` |
| Партия и смета | [Persistence/GoalSession](../../src/Persistence/GoalSession.cs) → [ResourceGoal](../../src/Features/Goals/ResourceGoal.cs) и [MaterialBudget](../../src/Features/Goals/MaterialBudget.cs) → [GoalsPanel](../../src/Features/Goals/GoalsPanel.cs) и `UI/GoalHud` |
| Покупатели и монеты | `Game/VendorQuoteReader` и `SaleRouteReader` → `Features/Recipes/ItemSales`, `ItemSalesPanel`. Номиналы в `Core/KeeperMoney` и `UI/NotebookMoney` |
| Персонажи и календарь | `Game/NpcPresence` → `NpcAvailability` → [NowPanel](../../src/Features/Now/NowPanel.cs). Переход к игровому разделу через `UI/QuestCharacterNavigation` |
| Задания и диалоги | [Features/Quests](../../src/Features/Quests) → `QuestGuideService.Describe` → `QuestHelpService.Describe` → `QuestPanel`. [Как проверить этап](DATA.md#задания) |
| F7 и наведение | `Game/WorldObjectRegistry`, `WorldObjectHitTest`, `WorldSpriteOutline` → [WorldObjectInspector](../../src/Features/World/WorldObjectInspector.cs) → `UI/WorldObjectLabelRenderer` |
| Окно и ввод | [UI/OverlayWindow](../../src/UI/OverlayWindow.cs), `Game/KeeperHotkeys` и `OverlayInputGuard`. Перехват зависит от положения указателя и фокуса |
| Текст и значки | [Localization](../../src/Localization) для авторских строк и [переводов](../../translations/README.ru.md), `Game/ItemLabels` и `ItemIcons` для игровых названий и спрайтов |
| Диагностика | `Host/KeeperDiagnostics` и `DiagnosticFiles` → `Features/Goals/BudgetReplay`. [Повтор расчёта](DIAGNOSTICS.md#как-повторить-расчёт-сметы) |
| Сохранение и выгрузка | [Persistence](../../src/Persistence) ведёт документы игрока. `Core/ExportCopy` → `Runtime/SnapshotExporter` записывает [диагностические снимки](DATA.md#экспорт-json) |

## Поручения с Keeper Agent

`AgentCraftClient` находит делегат `local.keeper.agent.craft.v1` в текущем AppDomain. Оба мода проверяют объект загруженной партии. Agent строит план в игровом потоке. Блокнот передаёт рецепт, режим, количество, выход за цикл и необязательный резерв. Запустить подготовку или выполнение можно отдельной командой с идентификатором просмотренного плана. После перезагрузки модуля опрос статуса возвращает текущий заказ без повторного запуска. При смене партии клиент сбрасывает состояние.

Блокнот публикует свою клавишу и видимость. При стандартной раскладке Agent переносит свою панель на F5 и скрывает её при открытии блокнота. F9 останавливает работу. Assistant также работает самостоятельно. Контракт загрузчика не изменился.

Поручение начинается в «Запасах», «Рецептах» или «Заданиях». `RecipesPanel.Errands` создаёт черновик, `ErrandStockContext` читает остатки по идентификатору ящика. Доступность проверяют по возможностям загруженной версии Agent. Числа рядом со строками помогают выбрать источник. Разрешение на перенос даёт только подтверждение свежего плана для того же объекта сохранения.

В документе плана есть необязательное поле `errandKits`. Комплект хранит название, позиции, количества и места. Повторный запуск требует нового расчёта. Разрешения на добычу и крафт, ход выполнения и квитанции в файл не попадают. `RecipesPanel.Receipts` показывает ответы Agent. Различай отсутствие сведений об остатке и наблюдаемый ноль. Проверки игрового ввода описаны в [повторе поручений](../../tools/ui-review/capture/ORDER_REPLAY.ru.md) и [режиме игрока](../../tools/ui-review/capture/NOTEBOOK_OPERATOR.ru.md).

## Границы изменений

- `CoreSource` в [Sources.props](../../Sources.props) объединяет логику без Unity. Игровые адаптеры и UI входят в `RuntimeSource`, загрузчик в `HostSource`, сравнение интерфейсов в `UiReviewSource`.
- В расчёте цели различай общий запас, выбранную зону, реальный доступ станка и источники. Один предмет может учитываться в нескольких показателях. В смете нескольких целей не выделяй одну и ту же единицу дважды.
- Наблюдатель изготовления обновляет `craftedCount`. «Иметь» зависит от текущего снимка. `hiddenFromHud` и выбор активной цели независимы. Старый план поддерживается для миграции и экспорта. Для текущей навигации используй `browser.page`.
- Сбой одного `RuntimeComponent` должен освободить его ресурсы и сохранить работу остальных. Проверяй ошибки в `Tick`, `Render` и обработчиках игры, повторную активацию и смену мира.

## Контракт загрузчика

Загрузчик находит глобальный тип `KeeperAssistant` через reflection. Сохраняй идентификатор `local.keeper.loader` и сигнатуры.

```text
Initialize(string, Action<string>, string) : void
Tick() : void
Render() : void
CaptureState() : string
TryStop() : bool
Resume() : void
```

1. Release (`KEEPER_RELEASE`) один раз проверяет SHA-256 встроенного runtime и запускает его без F9 и `current.txt`. В Development загрузчик читает имя и SHA-256 из `current.txt` и поддерживает замену через F9. Обе сборки вызывают `ConfigureDiagnostics` и `ConfigureHotkeys` до `Initialize`. Шаги 2 и 3 относятся к замене в Development.
2. `CaptureState` приостанавливает прежнюю версию, завершает принятые действия, сохраняет ввод, освобождает редактор и обработчики. Состояние окна, вкладок и несохранённые документы переходят кандидату.
3. Пока `TryStop` ждёт экспорт, старые `Tick` и `Render` приостановлены. При ошибке захвата, инициализации, остановки или таймауте `AbortSwap` сбрасывает кандидата и вызывает `Resume` старой версии.
4. `Initialize` не пишет профиль и не захватывает мышь. Игровые адаптеры подключаются на первом `Tick` принятой версии.

После изменения контракта запусти `LoaderLifecycleTests`, `RuntimeLifecycleTests` и `ContractTests` на собранной DLL. В игре проверь F9 при вводе имени сундука и во время экспорта. Замена самого загрузчика требует перезапуска.
