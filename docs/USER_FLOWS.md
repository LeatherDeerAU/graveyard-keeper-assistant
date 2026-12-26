# Player walkthroughs

**English** · [Русский](ru/USER_FLOWS.md)

Press F8 to open the notebook. The 0.5.0 examples use Graveyard Keeper 1.407 and a save copy with preset chest names, quantities and crafting progress. The optional Agent walkthrough uses the development build and actual inventory changes. Your stock and schedule may differ. Follow the links in the steps for English screenshots. The full [English gallery](nexus/en/nexus-draft.html) is available offline. Most of the detailed examples below use Russian game screens.

## Which chest holds my items?

Open Stock → By item and search for honey. Expand the row with 163 units and [mark the chest at home](nexus/en/gallery/01-honey.jpg) with 155. Press F8 and follow the arrow to the bed.

![1. Searching by item shows the total honey in stock](product/screenshots/routes/honey-search.webp)

![2. The chest at home holds 155. The mark button is on the right](product/screenshots/routes/honey-source.webp)

![3. The arrow points to the chest by the bed. The label shows honey, 155 and Chest 1](product/screenshots/routes/honey-marker.webp)

## How do I inspect something in a chest?

Hover over a bottle of wine in an open chest and press F6 to see buyers for that quality. Press Shift + F6 for uses. The item stays put. The hint disappears while you drag or rename something.

## How do I name a chest?

[Click the quill](nexus/en/gallery/02-apiary.jpg) beside the name, enter “Apiary” and press Enter. Search for “Apiary” under Stock → By storage. You can open the entry and mark the chest even when it’s empty.

![1. The open chest is called Apiary](product/screenshots/routes/apiary-name.webp)

![2. A search for Apiary finds the chest at home](product/screenshots/routes/apiary-storage.webp)

![3. The same chest now has an Apiary marker](product/screenshots/routes/apiary-marker.webp)

## What should I bring to the kitchen?

Open the berry juice recipe. The cooking table already has access to the berries. [Mark the apples](nexus/en/gallery/08-juice.jpg) and take three from chest 3. You can mark the table separately.

![1. One batch takes three apples from chest 3 and three berries already within reach](product/screenshots/routes/juice.webp)

![2. The marked cooking table now has a label](product/screenshots/routes/kitchen.webp)

## How do I make ten bottles of ink?

Open Ink under Recipes and check the [crafting chain](nexus/en/gallery/05-chain.jpg) for the black paint ingredients. Select + Goal → Craft more → 10. Two batches of five take two flasks, two units of water and two of paint. At 1/2, bring one more flask. Pin the goal and fold the window.

![1. Ink’s crafting chain shows water, flasks and the ingredients for black paint](product/screenshots/routes/ink-chain.webp)

![2. Craft more is set to 10](product/screenshots/routes/ink-en.webp)

![3. One of the two flasks needed for both batches is available](product/screenshots/routes/ink-partial.webp)

![4. At five out of five bottles, no more materials are needed](product/screenshots/routes/ink-ready.webp)

![5. A narrow window at 200% in English still shows total costs below the form](product/screenshots/routes/ink-compact.webp)

![6. The yard overlay shows ink at 0/10, two flasks, two water and two black paint](product/screenshots/routes/ink-hud.webp)

![Flasks and water for ink share a chest](product/screenshots/release-ink.webp)

## What does 20 out of 100 mean?

Five batches of four carrot cutlets produced 20. Eating them leaves the count unchanged. The remaining 80 need 40 carrots. A green 40/40 means the oven can already use them. Turn off this goal’s HUD badge to hide just this goal.

![Carrots and the available oven for the remaining batches](product/screenshots/carrot-detail.webp)

![Now and the overlay both show 20 of 100 cutlets made](product/screenshots/goals-overlay.webp)

![The overlay shows the crafted count and cost for ten bottles of ink](product/screenshots/goal-ingredients.webp)

![The saved goal remains when the overlay is off](product/screenshots/routes/goal-disabled.webp)

![Existing solution already satisfies a Have goal](product/screenshots/goal-health-progress.jpg)

## Do I have enough wood for two orders?

Open Now → Goals → Shared materials → [Show estimate](nexus/en/gallery/07-budget.jpg). Fences and crosses need 6 + 8 planks. Four of your ten are in the garden. Pick them up and craft four more. Select the planks to find chests, then choose Back to estimate.

## How do I delegate part of a recipe?

On the integration branch with Agent, open **Baked meat → Craft → Order**. Choose **Craft more**, enter **2** and preview the plan. On a save with one piece of flesh, a cooking table, an accessible oven and enough sticks, the plan shows both stations. **Prepare only** leaves one raw sliced meat in the bag. **Run order** also fires the oven. In the test save the oven used ten sticks for two portions. Check your own fuel line before starting.

For a missing station, follow the technology or blueprint link and check the plan again. For a stopped order, open it from recipe search and resume only after checking the reason. See [order controls](USAGE.md#delegate-a-recipe-with-keeper-agent).

Packing food for a trip? Open **Stock → Baked apple → Deliver**. Choose **Collect into bag** and select a chest. If you have one apple, a target of **5** adds four. Save the [kit](USAGE.md#moving-supplies) to collect only the shortfall next time.

![The order shows the cooking table, the oven and the cost of fuel](product/screenshots/routes/order-plan-en.webp)

![Prepare only leaves one portion of raw sliced meat in the bag](product/screenshots/routes/order-result-en.webp)

## What can I craft from my backpack?

Select Ready now under Recipes. Open Methods for health solution and [compare the yields](nexus/en/gallery/09-methods.jpg) at the hand mixer. Use Missing for ingredients you lack and No station for missing workstations.

![Health solution appears under Ready now in the test save](product/screenshots/routes/catalog.webp)

![Methods by workstation. At the hand mixer, cabbage yields three and carrots yield four](product/screenshots/routes/methods.webp)

![Missing ingredients and workstations](product/screenshots/backpack-methods.webp)

## What can I make with dough?

Open Dough → Uses. Choose bread from the nine direct uses. Select More recipes if the dish is hidden. The back arrow returns to dough.

![Bread, lasagna and other dishes under Uses (9)](product/screenshots/routes/dough.webp)

## How much peat do fertilizer and lawns take?

Open Uses for peat. Each of the four fertilizers takes 10. Collapse crafting and expand Buildings. The 2×3 and 2×4 lawns take one unit each. The 2×6 lawn takes two. Indirect chains appear below the divider.

![Fertilizers, peat costs and the collapsed buildings group](product/screenshots/routes/peat-uses.webp)

## Who should I talk to after a break?

In Quests select Available now. A request stays with the character who gave it. For example, the Merchant’s next step can point to Clotho. Open the [Astrologer’s dialogue history](nexus/en/gallery/16-diary.jpg) to remember why he needs acid.

![Gerry’s card shows the current step and meeting place](product/screenshots/native-gerry.webp)

![Available now keeps general quests and those with someone available to talk to](product/screenshots/routes/quest-list.webp)

![In the original conversation, the Astrologer explains why he needs acid and tools](product/screenshots/routes/quest-dialogue.webp)

![The Merchant owns this quest. Clotho is next, but she is away](product/screenshots/merchant.webp)

## How do I track a quest while playing?

Open the Astrologer’s request for acid. Select Show on HUD → ★ On HUD ›. Under Now, enable HUD for that row. Fold the notebook and open the [acid recipe](nexus/en/gallery/17-acid-recipe.jpg) directly from the goal.

![1. The status in the header links to goals. Preparation lists acid and its recipe](product/screenshots/routes/quest-card.webp)

![2. The Astrologer’s goal has a counter and HUD toggle on the right](product/screenshots/routes/quest-goal.webp)

![3. With the notebook folded, the overlay shows Acid, 0/1 and Open recipe](product/screenshots/routes/quest-hud.webp)

![Three items for the buffet tent on Witch Hill](product/screenshots/routes/tent-hud.webp)

## Where should I build a trunk?

Change the site on the building card. The workyard takes four simple iron parts and the garden takes two. Check local stock after switching sites.

![The workyard and its material costs](product/screenshots/yard-box-site.webp)

![The same trunk in the garden](product/screenshots/garden-box-site.webp)

## How do I pick a recipe with the keyboard?

Press F8, then Tab. Move right to Recipes, select a row with the arrow keys and press Enter. Esc returns to the list. Ctrl + Tab leaves the window open and gives control back to the game.

## How do I change the notebook language?

Choose the language in Graveyard Keeper settings. Russian and English are built in. For another language add a [JSON pack](../translations/README.md) to `BepInEx/KeeperAssistant/languages` and restart. Item names and original dialogue come from the game.

![After switching languages, the tabs read Now, Quests, Recipes and Stock](product/screenshots/routes/english.webp)

## How do I choose a buyer?

Open Firewood → Sell. [Compare payouts](nexus/en/gallery/04-prices.jpg) for the quantity you want. At zero stock the right side shows a reference unit price. Coins under a name show available funds. Use Map or mark the buyer to find them.

![Firewood buyers with unit prices, coins and map and marker buttons](product/screenshots/routes/buyers.webp)

![Unit price on the right, the Miller’s funds below his name on the left](product/screenshots/routes/miller.webp)

## What can I do today?

In Now, hover over a day to see the meeting place. “On the way” means the visitor is yet to start trading or has already left. Search for Horadric, open the map and find the Dead Horse entrance. Inside the tavern, mark him. Looking up another villager leaves the marker in place.

![1. The six-day cycle and the Inquisitor on Witch Hill on the day of Wrath](product/screenshots/routes/calendar.webp)

![2. Searching for Adam shows the pottery workshop and options to map or mark him](product/screenshots/routes/find-npc.webp)

![3. A marker at the Dead Horse entrance on the map](product/screenshots/routes/npc-map.webp)

![4. The arrow inside the tavern points to Horadric behind the counter](product/screenshots/routes/tavern.webp)

![Adam is selected in search while the marker stays on Horadric](product/screenshots/routes/move-marker.webp)

![The calendar in Now](product/screenshots/current-notebook.webp)

## How do I see workstations and check a crop?

[Press F7 in the yard](nexus/en/gallery/10-yard.jpg) to label workstations, chests and the well. [Hover over the crop](nexus/en/gallery/11-lentils.jpg). Growing wheat shows a percentage. A mature crop says “Ready to harvest”.

![1. F7 labels objects in the workyard](product/screenshots/routes/yard.webp)

![2. Wheat at 35% growth in an earlier version](product/screenshots/routes/wheat-growing.webp)

![3. Ripe lentils with a Ready to harvest hint](product/screenshots/routes/lentils-ready.webp)

## How do I report a bug?

Open the gear → About → Copy details. Paste the version and build in your report.

![The About screen with the active version, build and platform](product/screenshots/routes/about-en.png)

If stock disappears, open the gear → Report a bug and enable tracing. Return to the chest and repeat the action. [Create and review a ZIP](USAGE.md#report-a-bug). Include both the count you expected and the one you saw.
