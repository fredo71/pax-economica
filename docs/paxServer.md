# PaxServer

The web page for Pax Economica: a map that anyone with the link can open. This is where the project moves from documents to running code.

docs/architecture.md planned PaxServer as the engine's web host. It starts smaller, as just the map page, and grows into that role once the engine exists.

---

## Why This Exists

By 2026-09-23 the C# project had about 2,700 lines of docs and rules (CLAUDE.md plus docs/) and no code. The build order in docs/architecture.md has nine stages, and the AI (the part worth showing) only arrives at stage 7. Meanwhile the older Python engine (the `engine/` folder next to this repo, about 1,650 lines) actually ran.

So the approach changes:
- **Build something visible first, then grow it.**
- **Docs follow code.** Write down what exists and what was decided, not guesses about code nobody has written yet.
- **Small steps.** Run the page after each one.

### Which docs still apply

| Doc | Status |
|---|---|
| CLAUDE.md | applies: naming, comments and structure rules for all code, and how the page keeps its state |
| docs/engineSpec.md | applies: what the game means. Needed once the engine arrives |
| exemple/exemple.json | applies: the worked example document |
| docs/paxServer.md (this file) | the guide for PaxServer |
| docs/testing.md | its first section, what exists now, applies: the test project in `tests/`. The rest is the plan for the engine, on hold |
| docs/architecture.md, codeStructure.md, engineArchitecture.md, developmentProcess.md | on hold. They describe an engine that isn't built yet. Don't extend them; revisit once engine code exists |

---

## Goal: Milestone 1

A web page anyone with the link can open, showing a map. Each province is an SVG shape, coloured by the nation that owns it in the game document `europe.json`. No engine, no AI.

**Done when:**
- the link opens on a phone and on someone else's laptop
- you can drag and zoom, and changing an owner in `europe.json` changes the province's colour

---

## How It Fits Together

C# runs on the server. JavaScript runs in the browser. Browsers only run JavaScript, and the map libraries are JavaScript, so the page is written in TypeScript (JavaScript with types) and compiled to JavaScript. Not Blazor.

```
browser                               server (PaxServer, C#)
───────                               ──────────────────────
opens the link  ───────────────────►  sends index.html
reads it, runs main.js  ───────────►  sends main.js and the modules it imports
                                      (Leaflet comes from a CDN)
main.js asks for the map file  ────►  sends provinces.geojson
Leaflet draws each province as an SVG <path>, grey for now
     tab has no game yet  ─────────►  POST /api/game creates one, sends its token
     and for the game  ────────────►  GET /api/game/{token} sends the game view
each province takes its owner's colour, each entity gets its dot
Next turn button  ─────────────────►  POST /api/game/{token}/tick runs a tick
then asks for the game view again: provinces are recoloured, dots slide to their new province
```

Each browser tab plays its own game. `POST /api/game` loads `europe.json` into a new game state, keeps it in memory under a new token, and sends the token back. The page keeps the token in the tab's `sessionStorage`, so a refresh finds the same game and a new tab starts a new one. A game nobody reads or ticks for 30 minutes is dropped; the tab then gets a 404 and starts a new game.

**The split, decided:** the server keeps the game state and sends the page a **game view** built from it (`GameView.cs`): flat lists holding only what the page shows, with nothing left to look up. The page knows that view *and* the outlines, and matches the two by province id. The game state stays nested because formulas and the AI read it by path; the page has no use for that shape. This replaces the earlier decision that the server never shapes data for the page: the page was rebuilding what the server already knew (entity ids, owners), and formulas could be read with F12.

### Vocabulary

| Word | Means | In code |
|---|---|---|
| **map file** | `provinces.geojson`: every province's outline. Fixed for a whole game | `mapFileUrl` |
| **province outline** | one entry of the map file: an id and a polygon. Only the drawing uses it | `Outline`, `outlines` |
| **game document** | `europe.json`: the starting state of a game, formulas included. Loaded each time a game is created | `GameStateBuilder` |
| **game state** | the game document loaded into memory and ticked from there. It never leaves the server | `GameState` (C#) |
| **game view** | what the page shows of a game state, as flat lists of provinces and entities | `GameView` (C#); `Game` (page) |
| **token** | the id of one game, made by the server when the game is created. The page keeps it per tab and puts it in every game address | `Guid token` (C#); `token`, `tokenStorageKey` (page) |
| **path** | where a value sits, as a formula writes it: `provinces.ad_06.institution_economy_province.gdp`, `world.technology.tech` | `Value.Path`, `GameState.FindValue` |
| **province shape** | one province drawn on the map: its outline, its colour and its click | `ProvinceShape` |
| **dot** | what is drawn for an entity. Its **target** is the place on the map it slides to, not the province an army marches to, which is the army's own `destination` value | `EntityDot` |

Addresses end in `Url` (where to download).

**The three files:**

| File | Lives | Changes | Holds |
|---|---|---|---|
| map file (`provinces.geojson`) | sent to the page once | never during a game | province outlines: ids and polygons only |
| game document (`europe.json`) | server, read each time a game is created | never: edited by hand between runs | the starting state (format below) |
| game state | server memory, one per game | every tick | the game document's shape, with each value's `calculated_value` brought up to date. The page gets a game view of it from `GET /api/game/{token}`, and matches it with the outlines by province id |

A province's outline and id are fixed. Everything else about it (owner, name, values) lives in the game state and can change.

### The game document's format

```
Turn                    0
Seed                    1: every draw of chance is a hash of it and of where it is drawn
Player                  the tag of the nation being played. Required
Actions.<id>            DisplayName, Description, Condition, Parameters (Name, Type, Condition), Effects (EffectType, Value, To)
Institution             the institution templates: the schema every institution follows
Functions               the scenario's functions: each a typed Python def, as a list of source lines, keyed by name
Entity                  the entity templates: one whole entity per type, standing nowhere, that new ones are copied from
Actor.<tag>             Name, Colour, Institution, Creates, Entity
Creates.<name>          Count, Template, Location
Entity.<id>             Name, Type, Destroyed_when, Location (a value of type ref(province)), Institution. The id is unique within its actor
Provinces.<id>          Name, Owner (a value of type ref(actor)), Modifier, Institution
World                   Institution
Institution.<name>      DisplayName, Values, and on a template Actions: the ids of the actions done on it
Values.<name>           DisplayName, Type, Kind, Formula, calculated_value, Unit, Description, Modifiable_by / Writable_by
DestroyedEntities       the ids of the entities that are gone, written by the engine
```

- **`Formula`** is evaluated every tick, plain numbers included (`"0.5"`).
- **`Kind`** is `formula` when left out. A `changeable` value has no `Formula`: it keeps its `calculated_value` until an action changes it. `value` is accepted and means the same as `formula`. Anything else is refused. A value and its template are both changeable, or neither is.
- **`Actions`** are what the player can do (see Actions below). Every field must be written.
- **`calculated_value`** is what the last tick produced: a JSON number for a `float` or `int` (an `int` must be whole), `true`/`false` for a `bool`, a string for a `str`, a province id as a string for a `ref(province)`, an actor tag for a `ref(actor)`, an entity id written `bel.army_1` for a `ref(entity)`, or a JSON array of those for a `list[...]`. It must fit the value's `Type`, checked as the document is read; a stored province, actor or entity must also exist, checked by the game state once everything is read (`CheckStoredRefs`).
- **`Seed`** may be left out, and is then 0.
- **`DisplayName`** and **`Unit`** are for the page (`"GDP"`, `" M$"`).
- **The top-level `Institution` block holds one template per institution** (in `europe.json`: `institution_economy_province`, `institution_geography`, `technology`, `statistics`, `institution_nation`, `institution_army`), each listing the values an instance may carry, with their `Type` and a `calculated_value`. It is the schema, checked at load (see Planned: the formula language), and kept, but never ticked. An entity's `Location` and a province's `Owner` are not on any template: every entity and every province has one. An `Owner` may be `nobody`, and a formula of `prev.base` keeps it as it is.
- **The top-level `Entity` block holds one template per entity type** (in `europe.json`: `entity_army`), written like any entity, `Type` included. Every entity's `Type` names one, and an entity may carry fewer institutions than its template but none the template lacks. Its formulas are checked when a game is created, and it is never ticked.
- **`Destroyed_when`** is a true/false formula on an entity, evaluated every tick with the rest. When it is true the entity is removed at the end of that tick; left out, nothing can destroy it. Since it reads the turn before, an army stays one turn at 0 men, where every other formula can still see it. A stored ref to it becomes `nothing`, a stored list loses it, and its id joins `DestroyedEntities`, so a formula naming it by its path reads `nothing` from then on, where an id that never existed is refused.
- **`Creates`** is what a nation creates on its own (engineSpec.md §10.8): each tick, `Count` copies of the entity template `Template`, standing at `Location`. `Count` (an `int`) and `Location` (a `ref(province)`) are formulas. The rule's name gives the ids: `army` gives `army_2`, then `army_3`. A nation holds 100 entities at most.
- **Read but dropped on load:** `Modifier`, `Modifiable_by` and `Writable_by`. A loaded game state doesn't keep them, so they're gone after the first tick.

### Checking what arrives

The server does the checking, when it creates a game (`GameStateBuilder`, `GameState`): names and colours, owners and locations that exist, an outline for every province and the reverse. The page receives what our own C# just built, so it checks no fields: `game.ts` declares the same fields by hand. A field renamed on one side only would show as "undefined" on the page, so `GameViewTests` pins every field the page reads.

The page only checks that the two things it puts together match. A province with no outline, or an outline with no province, is written in the red box and skipped, and the rest carries on. A download that fails is written there too.

Not checked on purpose: game logic (is this figure plausible, can this army be there). That is the engine's job, and a second copy in TypeScript would drift from it.

### Actions

An action is done on one institution, and only changes that institution's changeable values.

- **Listing:** `GET /api/game/{token}/actions?holder=actors.fra.entities.army_1` gives the actions of everything that holder carries whose `Condition` is true, each with the institution's path (`target`). A `ref(...)` parameter comes with its `choices`: every province, nation or entity its own `Condition` accepts, possibly none. Any other type has `null`, lists included, and is only checked when the action is run.
- **Running:** `POST /api/game/{token}/action` with `{ "Action": "move", "Target": "actors.fra.entities.army_1.institution_army", "Arguments": { "goal": "fr_18" } }`. It is done at once, without waiting for the next turn, and answers OK. A refused one answers 400 with a `message` for the player, is written to `notices.log`, and changes nothing.
- **What the formulas read:** what any formula on that institution reads, plus `player`. A parameter's condition also reads that parameter, and an effect's `To` reads them all. In `To`, `goal` is the parameter, `'goal'` a text and `provinces.fr_18` that province.
- **On the page:** the province and entity panels end with an Actions block, hidden when there is nothing to do. One piece of code draws every action from what the server lists: a text box per parameter, with the allowed ids under it, and a Done button. A new action needs no page code. An id is typed as it is, a number, `true`/`false` or a list as JSON writes it (`["fr_18", "fr_49"]`). What was typed is kept, for every holder, until that action's Done works or the page is refreshed.
- **Mistakes:** a missing field, a formula that cannot be read, an unknown type of effect, or an action or a value that does not exist refuses the game (`ActionChecker`). A misspelt name inside a formula only shows once the action is on a real institution: that condition then counts as false, and the reason is logged.

**The server decides, the page shows:**
- the page decides how facts look, and never changes the game itself: it only shows the last view the server sent, because the server's document is the state

Anything sent can be read with F12. The game view already leaves formulas out; once the game holds something a player mustn't see, `GameViewBuilder` is the place to leave it out.

---

## Files

| File | Job | State |
|---|---|---|
| `Program.cs` | the server: creates the one `GameManager`, hands out everything in `wwwroot/`, `/` gives `index.html`, and adds the API. Registers `.geojson`, which it would otherwise refuse with a 404 | done |
| `Scripts/BackEnd/api.cs` | `POST /api/game` creates a game and sends its token; `GET /api/game/{token}` sends its game view; `POST /api/game/{token}/tick` runs one tick; `GET .../actions` lists what a holder can do and `POST .../action` runs one action, a refusal being a 400 with a `message`. All but the first answer 404 for an unknown or expired token | done |
| `Scripts/BackEnd/GameManager.cs` | holds every game under its token, in a `MemoryCache` that drops a game after 30 minutes unused. A `Game` is just its state and its lock: `RunTick` and `RunAction` take that lock, so two changes to the same game never run at once (one would be lost); other games and reads are never blocked | done |
| `Scripts/BackEnd/GameStateBuilder.cs` | reads `europe.json` when a game is created, and throws if a province has no outline in the map file or an outline has no province, if any function fails its check, or if any formula fails its type check, an entity template's included (one of each is tried on a nation, in a copy of the game), listing every problem (`POST /api/game` then answers 500). Functions are checked before formulas, since formulas call them. It only reads the outlines' ids. `Build(gameStatePath, mapPath)` does the same for any pair of files, which is how the tests load their own worlds | done |
| `Scripts/BackEnd/NoticeLog.cs` | `Write`: every notice (what the engine answered instead of failing) goes to the console and is appended to `notices.log`, in the folder the server or the tests run from, ignored by git. `StartNew` empties it: the server does so when it starts, so the file holds one run. `ReadAll` is for the tests. A lock keeps games ticking at once from writing over each other | done |
| `Scripts/BackEnd/GameState.cs` | the game state: `GameState`, `Actor`, `Province`, `World`, `Institution`, `Value`, in the game document's shape. Each constructor checks its own fields; the game state also checks that every institution follows its template (`CheckInstitutionsFollowTemplates`: it has one, and each value it carries is declared there with the same `Type`, changeable in both or in neither), that every entity follows its own (`CheckEntitiesFollowTemplates`), and that every stored province, actor and entity exists, templates included (`CheckStoredRefs`). `Templates` holds the top-level `Institution` block, `EntityTemplates` the `Entity` one. `RemoveEntity` takes an entity out, along with every stored ref to it; `AddEntity` copies a template into a nation, under the next number never used for that name. `CreationRule` is one entry of a nation's `Creates`, and `CheckCreationRules` checks its name and its template. The game state gives every value its path (`AssignPaths`) and finds a value by path (`FindValue`: each class handles its own step and hands the rest down; a holder that exists but does not carry the value gives the template's value, so the type check reads its `Type` and the evaluator its `calculated_value`; `null` when the holder or the template is missing). An entity's `Location` is a value like any other, at `actors.bel.entities.army_1.location`, and so is a province's `Owner`, at `provinces.be_wlx.owner`. `FindProvinceValue` reads a value on a province by id, falling back to its template (`nowhere` always does). `FindProvinceId` tells whether a path stops at a province (`provinces.be_wlx`, or `provinces.nowhere`). `NowhereId` is the default province: an id naming no province, accepted wherever a province is stored, and refused as the id of a real one. `FindActorTag` does the same for actors (`actors.bel`), and `FindProvinceOwner` reads a province's `owner`. `NobodyTag` is the default actor, and the owner of nowhere. Entities the same way: `FindEntityId` (`actors.bel.entities.army_1`), `FindEntityValue`, `FindEntityOwner` (the actor it is filed under), `FindEntityLocation`; `NothingId` is the default entity, owned by nobody and standing nowhere. `FindActorValue` and `FindProvinceValue` read a value on a holder by id, `FindTemplateValue` on a template, and `IsCarriedBy` answers `hasattr`. `ListProvinceIds`, `ListActorTags` and `ListEntityIds` give the roots, sorted. It also holds `Turn`, `Seed` and `Functions` (each function's source lines, by name). `Copy()` is a full copy through JSON | done |
| `Scripts/BackEnd/ResultJsonConverter.cs` | reads a `calculated_value` by its JSON token alone: a number gives a `NumberResult`, `true`/`false` a `BooleanResult`, a string a `TextResult`, an array a `JsonArrayResult` of items read the same way (what they mean is said by the `Type`, as for a string), and anything else refuses the document. Writes every result back as a plain number, bool, string or array | done |
| `Scripts/BackEnd/GameView.cs` | `GameView` and the records inside it: what the page receives. `GameViewBuilder.Build(state)` builds it: an entity's id with its owner's tag (`bel.army_1`), each owner written out in full (a fixed grey "Nobody" for an unowned province), `null` as the location of an entity standing nowhere, and each value's figure without its formula | done |
| `Scripts/BackEnd/StoredResults.cs` | `ConvertToDeclaredType`, called by `Value`'s constructor: gives what was read the meaning its `Type` says (a `TextResult` under `ref(province)` becomes a `ProvinceResult`; a `JsonArrayResult` under `list[T]` becomes a `ListResult` carrying `T`, each item converted with it), and refuses a result that does not fit. Covers `float`, `int` (whole numbers only), `bool`, `str`, the three refs and lists. It never checks that a province exists. Needed because the serializer only builds a constructor argument of its property's own type, so `Value` cannot receive the raw JSON | done |
| `Scripts/BackEnd/GameStateChecks.cs` | the rules fields must obey (actor tags, colours, finite figures) and `Require`, which refuses a broken one | done |
| `Scripts/BackEnd/Engine/TickRunner.cs` | `RunTick`: copies the state, recalculates every value that is not changeable from the *previous* state (so the order never matters), removes the entities whose `Destroyed_when` came out true, creates those the `Creates` rules count, then advances the turn | done |
| `Scripts/BackEnd/Engine/ScenarioAction.cs` | the records of an action: `ScenarioAction`, its `ActionParameter`s and `ActionEffect`s, and `ActionOrder`, what the page sends to run one | done |
| `Scripts/BackEnd/Engine/ActionChecker.cs` | `CheckActions`, run when a game is created: every mistake that shows without a real institution | done |
| `Scripts/BackEnd/Engine/ActionLister.cs` | `ListActions`: what the player can do on one holder, with the possible choices | done |
| `Scripts/BackEnd/Engine/ActionRunner.cs` | `RunAction`: checks an order, calculates every effect, then writes them all on a copy of the game | done |
| `Scripts/BackEnd/Engine/ActionFormulas.cs` | type-checks and evaluates an action's formula, with `player` and the parameters as its local names. Shared by the lister and the runner | done |
| `Scripts/BackEnd/Engine/TokenReader.cs`, `Token.cs`, `TokenKind.cs` | `ReadTokens` cuts a formula into tokens, each token's kind decided by its first character. Keywords (including a function's `def`, `return`, `elif`, `break`, `continue`) and symbols (including `->`) are two lookup tables | done |
| `Scripts/BackEnd/Engine/SyntaxTreeBuilder.cs`, `SyntaxNode.cs` | `BuildTree` takes the formula's text, has `TokenReader` cut it into tokens, and turns them into the formula's tree, one function per priority level, loosest first. Covers the whole syntax of engineSpec.md §2; one record per kind of node | done |
| `Scripts/BackEnd/Engine/FormulaEvaluator.cs`, `Result.cs` | `Evaluate` builds the tree and walks it against the previous state; each part gives a `Result` (a number, a bool, a text, a province, an actor, an entity, or a list carrying its element type), and a value stores the `Result` its formula gave, as it is. `FindDefault` gives each type's default. The walk covers numbers, `+ - * /`, unary minus, names (`prev.base`, siblings, full paths, provinces: `provinces.be_wlx`, and steps through a ref: `prev.base.institution_geography.neighbors`, read on the province or its template, `StepThroughRef`), and bools: comparisons (chained; `==` also between two provinces), `and`/`or` (both sides always evaluated), `not`, `True`/`False`, `a if c else b`, and lists: `list[T](...)`, `xs[i]` (truncated, negative from the end, clamped past either end; an empty list gives its element type's default, `nowhere` for a province), `len`, `in`/`not in`; comprehensions (`e for x in xs if c`, each item held by a local name in an `EvaluationScope`), the roots `provinces` and `actors`, the reducers `sum`, `avg`, `min`, `max`, `any`, `all` (each defined on an empty list), `min`/`max` with `key=lambda` (the item, ties to the earliest), actors (`actors.bel`) and a province's `owner` (`p.owner`); slice 4's `int` arithmetic (`//` and `%` with Python's sign rule, `**`, where a negative number to a fractional power gives 0 and a notice), the number functions, `@Province`/`@Actor`/`@Entity` (`FindNearestHolder`, read from the value's path), entities (`e.location`, `e.owner`, the `entities` root), chance (through `FormulaChance`), `hasattr`, `flatten`, and calls to scenario functions (through `FunctionRunner`). Where it answers instead of failing it prints a notice, its figures written with the invariant culture (`0.5`, never `0,5`). Any other node prints "not supported yet". Nothing here can fail on a formula that passed the type check, so any problem (a formula that cannot be read, a node not supported, a name that finds nothing, a result of the wrong kind) is a bug in the type check, and throws with the path, formula, position and reason. Division by zero and huge figures follow §2's saturation rule | in progress |
| `Scripts/BackEnd/Engine/FormulaTypeChecker.cs`, `FormulaType.cs` | `CheckFormula` works out the type of every part of a formula without evaluating it (`int`, `float`, `bool`, `str`, province, actor, entity, or a list of any of these), in a `TypeScope` (`FormulaScope.cs`: the game state, the value, and the local names a comprehension or a lambda brings) and lists every problem, with its position. A name's type is the declared `Type` of the value it points at; through a ref (`FindRefStepType`), the template's. A list is written `list[T](...)`, its `T` read by `ReadWrittenType` with the same reader as a declared `Type`; a bare `[a, b]` is refused anywhere else. `==` between two lists, and `in` on a list of lists, are refused for now, since a `ListResult` compares its items by reference. A comprehension is accepted only inside `list[T](...)` or a reducer, a lambda only as the `key=` of `min` or `max`, whose list must be a typed list so an empty one knows its default. A local name may not reuse a root's or a built-in's. When an operand has the wrong type, its parent gives no type at all instead of a guess, so each mistake is reported once rather than again by every node above it. `FindNodeType`, `IsAssignable` (an int fits where a float is expected) and `Describe` are public for `FunctionChecker`. Run on every formula when a game is created | in progress |
| `Scripts/BackEnd/Engine/ScenarioFunction.cs`, `FunctionReader.cs` | the records of a function (`ScenarioFunction`, its parameters, one record per kind of statement, each with its `SourceLine`) and `ReadFunction`, which reads its source lines: blocks by indentation as in Python, each line cut into tokens on its own, and the parts that are expressions built by `SyntaxTreeBuilder.BuildTree(tokens)` | in progress |
| `Scripts/BackEnd/Engine/FunctionChecker.cs` | `CheckFunctions`, run when a game is created before the formulas: each statement's expressions checked by `FormulaTypeChecker` in a scope of the parameters and locals so far; a local keeps its first type and lives in its block; the last statement a `return`; `break` and `continue` only in a loop; no recursion, directly or through other functions | in progress |
| `Scripts/BackEnd/Engine/FunctionRunner.cs` | `Run`: the statements walked with the function's own locals, lists as values, `range` never built as a list, and a budget of 100,000 steps per call, past which the function gives its result type's default and logs | in progress |
| `Scripts/BackEnd/Engine/FormulaChance.cs` | `Draw`: a figure in [0, 1) as a fixed hash (FNV-1a, finished by SplitMix64) of the seed, the turn, and the place `DescribePlace` gives: the value's path, the call's position and the local names, after the place of the call that ran the function, if any. Never .NET's string hash, which changes between runs | in progress |
| `Scripts/BackEnd/Engine/FormulaNames.cs` | `FindPath` turns a name in a formula (`prev.base`, `growth`, `world.technology.tech`) into the path of the value it means, and names the built-ins: every built-in function, `key`, `list[T](...)` (`IsTypedListCall`) and the reserved names. It also decides, from the writing alone, whether `X.owner` or `X.location` reads a field (`FindFieldStep`) or is a step through a ref (`FindRefStep`), and finds the holder `@Kind` names (`FindNearestHolder`). `CreateStatementValue` gives a function's statement a stand-in value, at the path `functions.<name> line <n>`, so its messages and its draws of chance have a place. Shared by the evaluator and the type check, so a name finds the same value in both | done |
| `wwwroot/index.html` | the page skeleton: loads Leaflet and the stylesheets, holds the map, the Next turn button, the side panel (hidden until a province is selected) with its `<template>`s, and the text boxes. The button starts switched off, until the first game is shown | done |
| `wwwroot/styles/` | one stylesheet per feature: `page.css` (whole page, text boxes), `map.css` (map, outlines, and the container that keeps Leaflet's layers underneath), `panel.css` (the side panel) | done |
| `Scripts/FrontEnd/main.ts` | entry point: creates the map, then shows the tab's game by handing it to the map and both panels. The Next turn button runs a tick, then shows the game again; it is off meanwhile, since the answers to two quick clicks could arrive in the wrong order. `showCurrentGame` is also called once an action is done; an older answer never replaces a newer one. Any failure shows as red text | done |
| `Scripts/FrontEnd/gameApi.ts` | the page's calls to the server, and the only file that knows the tab's token (in `sessionStorage`): `fetchCurrentGame` (creates a game when there is none or it has expired), `runTick`, `fetchActions(holderPath)` and `runAction(order)`, which gives the reason of a refusal, or `null` when it is done | done |
| `Scripts/FrontEnd/action.ts` | the types of an action as `ActionLister.cs` sends it, and of the order sent back. No code | done |
| `Scripts/FrontEnd/actionPanel.ts` | `ActionPanel`: the Actions block of one panel (`showProvince.ts` and `showEntity.ts` each have one). Asks the server for the holder's actions when it is selected and again each turn. Keeps what is open, what was typed (one draft per action and institution) and how the last order went. Typing is the one change that does not redraw: a rebuilt box would lose the cursor | done |
| `Scripts/FrontEnd/showProvince.ts` | the side panel: province name, owner (name and colour swatch), then one collapsible block per institution with one row per value (name, figure, description if it has one). Hidden when nothing is selected (a sea click). Keeps its own state (the game, the selected province's id, and which institutions are open, by name) and changes it only through `showGame`, `selectProvince` and `setInstitutionOpen`, each redrawing the panel. So the selection and the open blocks survive a new turn, and a block stays open across provinces | done |
| `Scripts/FrontEnd/sidePanel.ts` | decides which panel is shown, the province's or the entity's, and hands the game to both. `hideEntity` closes the entity's when that entity is gone | done |
| `Scripts/FrontEnd/showEntity.ts` | the entity panel: its name, owner, and a button to its location, which selects that province. An entity standing nowhere shows "Nowhere" on a disabled button. It does not show the entity's institutions yet | done |
| `Scripts/FrontEnd/game.ts` | the types of what the server sends, field for field as `GameView.cs` builds it. No code | done |
| `Scripts/FrontEnd/map.ts` | `createMap` runs once: it creates the map, downloads the outlines and makes a `ProvinceShape` for each. `updateMap(game)` runs every turn: it recolours the provinces, then adds the missing dots, removes the leftover ones and gives every dot its target. The map itself is kept, so zoom and position survive a turn. Every frame, it moves the dots (`requestAnimationFrame`). A sea click hides the panels | done |
| `Scripts/FrontEnd/mapEdges.ts` | moves the map while the mouse rests at an edge of it, after a short wait. Not while a button is held, over a panel, or with a finger. The middle button needs no code: Leaflet moves the map with it as with the left one | done |
| `Scripts/FrontEnd/provinceShape.ts` | `ProvinceShape`: one province on the map. Created once; only its colour changes. Its click passes its id to both panels | done |
| `Scripts/FrontEnd/entityDot.ts` | `EntityDot`: one entity's dot. It knows where it is and its target, and each frame moves toward it in a straight line at a constant speed (2 degrees a second, about a second to a neighbouring province). Its click opens the entity's panel | done |
| `Scripts/FrontEnd/debugPanel.ts` | prints the selected province as raw text, and empties on a sea click. Keeps its own copy of the game and the selected id, through its own `showGame` and `selectProvince`. Only switched on when the page runs on localhost (both actions check it); the code still reaches production, switched off | done |
| `Scripts/FrontEnd/pageElements.ts` | finds what is in `index.html`, for the other modules: `findElement`, and `cloneTemplate` and `findIn` for the `<template>`s | done |
| `Scripts/FrontEnd/errorBox.ts` | the red box: `reportProblem`, `clearProblems`, and `describeError`, the message of anything caught | done |
| `wwwroot/*.js` | compiled from `Scripts/FrontEnd/`, loaded by the browser as modules. Never edit by hand; not committed | generated |
| `wwwroot/provinces.geojson` | the map file: province outlines, each with only an `id` (`fr_75`). For now: 385 European provinces merged from Natural Earth admin-1 regions, one province per line, sorted by id. Made by the scripts in `tools/map/`, which are local only (ignored by git) | test data |
| `wwwroot/europe.json` | the game document (format above): 55 modern nations (`Actor`), each with `institution_nation.gdp`; 385 provinces, each with the economy institution (`gdp`, `growth`) and `institution_geography.neighbors`; `World` (`technology.tech`, which `gdp`'s formula reads, and `statistics`); two armies (`bel.army_1`, `fra.army_1`, slices 4 and 5) and their template `entity_army`; and the functions `next_step` and `occupier`. Every province's `Owner` is `occupier(@Province, prev.base)`: an army takes the province it stands on for its nation, unless the owner has one there too. Belgium and France each raise one army a turn until they hold three. An army goes where "Move" sends it, to any province, and stands still with no destination (`nowhere`) or with one no route reaches; only `bel.army_1` still wanders at random. The economy institution and `World` were copied from exemple.json, but the format has since moved away from it: `Formula` instead of `Value`, plus `Turn`, `DisplayName` and `Unit`. `gdp` is made up from each province's area. Generated once by `tools/map/makeScenario.js`, edited by hand from then on. Being in `wwwroot/`, it can also be downloaded as a raw file | test data |
| `tests/PaxServer.Tests/` | the tests (docs/testing.md, what exists now): xUnit, run with `dotnet test` from that folder | done |
| `tsconfig.json` | TypeScript settings, shared by the build and the editor | done |
| `package.json` | TypeScript, and Leaflet's and GeoJSON's type definitions, from npm | done |
| `.vscode/tasks.json` (repo root) | compiles TypeScript on every save | done |

---

## Choices

| Choice | Picked | Why | Not picked |
|---|---|---|---|
| Map library | Leaflet | free, small, widely known. Draws shapes as SVG, with pan, zoom, click and touch built in. Works without a street map underneath, and supports made-up maps too (`CRS.Simple`) | MapLibre GL (labels need a font server), D3 (you build pan and zoom yourself), Phaser/PixiJS (no map features), Blazor map components (paid) |
| Page language | TypeScript | mistakes in the page code fail the build, instead of failing silently in the browser. Compiles to the JavaScript Leaflet expects; clean split from the C# | plain JavaScript (no checks), Blazor (the map would still need JavaScript, plus glue code between the two) |
| Map data | Natural Earth admin-1 regions (1:10m), Europe only, merged to about Poland's average province size (19,500 km²) | public domain. Modern regions stand in for provinces until period provinces are drawn by hand. Raw admin-1 is very uneven (Slovenia 193 regions, Germany 16), so a script merged each region under 65% of the target into a neighbour of the same country, same statistical region preferred. A province wrapped entirely by another of the same country joins it. Provinces already larger (Russian oblasts, Bavaria) stay as they are: splitting needs finer data. Outlines simplified with mapshaper to 0.4 MB, shared borders kept aligned. `id` is the ISO 3166-2 code of the largest merged region, lowercase with an underscore (`fr_75`), because a hyphen could read as minus inside a formula. Crimea is grouped with Ukraine, following its ISO code | NUTS 2 (sized by population not area, EU only, licence conditions); historical-basemaps (past borders, but GPL-3.0) |
| Outlines vs state | two files, joined by province `id` | outlines never change, are large, and the engine never reads them. Putting them in the game document would bloat every save, tick and AI call. A nation's shape is the provinces it owns, so borders move and new nations appear without touching a coordinate. The document will name its map file | shapes inside the game document (the AI would have to draw coordinates, and would do it badly); shapes hard-coded in the page |
| What the page receives | the game state as the server holds it, in the game document's shape | the server knows only the game state and province ids; the page knows the outlines too, and does all shaping for display. One format, no conversion code on the server to keep in step with the page | a separate page-only shape built by the server (the earlier plan: hides formulas from F12, but every new field must be added in two formats); the server sending HTML panels (breaks "the page decides how things look") |
| Evaluating formulas | text to tokens, tokens to a tree (one function per priority level), then a walk of the tree. All three are rebuilt every tick from the formula's text | a comprehension or `lambda` runs its body once per element, `and` must skip its right side, and types are checked at load: none of this works while calculating as the text is read. Rebuilding every tick is the plain version: it cost about a millisecond for 771 formulas, and about 180 ms for 1,222 once the French army's pathfinding ran every tick; keeping each value's tree only if that ever measures too slow | calculating as the text is read (the first version, about 150 lines; it could not grow past arithmetic); a parser generator such as ANTLR (generated code nobody reads, worse error messages, and the AI fixes its formulas from those messages); one loop with a priority table instead of a function per level (fewer functions, harder to follow) |
| What a formula reads | only the previous tick's state | order within a tick can't change the result (§1), so values are filled in any order | reading the state being written (the result would depend on the order) |
| A problem in a formula | refused when the game is created, by the type check, listing every problem with its position; during a tick, the evaluator throws | a bad formula is bad input, so it is caught where input is checked, once. Everything the evaluator cannot do, the type check refuses, so a failure during a tick can only be a bug in the engine, which is when throwing is right | printing the problem during the tick and giving 0 (the first version: a typo read 0 forever, and a province had no 0 to give); giving the type's default (hides the bug) |
| Where a write lands | in `calculated_value`, and only on a `changeable` value, which has no formula | nothing recalculates it, so a write is never undone by the next tick, and nothing has to be turned back into formula text. A value that is both calculated and changed is split: `treasury = earned - spent`, with `earned` and `spent` changeable | replacing the `Formula` text (the earlier choice: it destroys the rule the value followed) |
| Telling games apart | a token per game, made by the server, kept in the tab's `sessionStorage` and put in the address (`/api/game/{token}`). Held in a `MemoryCache` with a 30-minute sliding expiry | `sessionStorage` is one per tab and survives a refresh. The server makes the token, so it never has to accept an id it doesn't know. The cache drops idle games with no sweeping code. A duplicated tab copies `sessionStorage` and shares the game; a closed tab's game waits out its 30 minutes | the ASP.NET session (its cookie is shared by every tab, it stores only bytes, and its expiry wouldn't free our games); a cookie (same sharing); the token in the page address (anyone with the link plays the same game); a `GET` that creates a game for an unknown token (an expired game would silently restart) |
| Two ticks or actions at once | a lock in each `Game` (state + lock, in `GameManager.cs`) | the same game ticked twice at once would lose one tick. The lock sits beside the game state, not on it, because each tick replaces the state object. One lock per game, so other games and reads are never blocked. A second tick waits its turn | a "taken" flag (checking and taking would race, and a crash would leave it taken); locking the game state object (the second tick would lock the old state); refusing the second tick with a 409 (possible later with `Monitor.TryEnter`, if a button gets spammed) |
| What the server sends | a game view: flat lists, owners written out in full, one request for everything | the page shows it as it comes, with nothing to rebuild. One request, because one per list could return two different turns. Institutions stay inside their province, the only place the page shows them. The cost: a new field has to be added to `GameView.cs` and `game.ts` | the whole game state (the page undid its nesting, rebuilt ids, and received every formula) |
| Checking downloads | no field checks on the page; a C# test pins the fields | the server already checks the document, and what it sends is built by one class: a field missing from one entity would be missing from all | Zod schemas and reference checks on the page (what we had: 215 lines repeating the server's checks) |
| Moving the dots | each dot keeps its position and target, and moves at a constant speed every frame | a long move takes longer, like a march, and a turn started mid-move just changes the target | easing a fraction of the way each frame (slows down and never arrives); a fixed time per move (each dot must also remember where and when it started) |
| Debug output | the raw-text box, switched on only on localhost | helps build the panel without showing players raw data | a `?debug` switch in the address; the server leaving it out in production (worth it once it shows anything secret) |
| What a click changes | `ProvinceShape` and `EntityDot` call the panels directly | each object on the map handles its own click, and a province's id never changes, so its click is set once. The cost: both import the panels, and every new click effect lands there | a list of listeners passed in by `map.ts` (keeps the objects unaware of the panels, but the calls are hidden behind a parameter) |
| Where the selection lives | in each panel: `showProvince.ts` and `debugPanel.ts` each keep the game and the selected id, and the objects on the map pass clicks on | a file keeps the state its own view needs (CLAUDE.md, State in the page), and the map doesn't show the selection. An id, not a `Province`, because each turn brings a new game with new `Province` objects | `map.ts` keeping the selection and handing each panel the `Province` to show (the panels then can't redraw on their own, e.g. when a block is opened) |
| Telling a sea click from a province click | the map's click handler ignores clicks whose element has the `province` class | the map hears every click, province clicks included. The class check only reads the click, so neither handler depends on the other or on which runs first | `bubblingMouseEvents: false` or `stopPropagation` on the provinces (switches off Leaflet behaviour, invisible where the map handler is written); a flag set by the province handler and read by the map's (depends on order, and must be reset) |
| Nation colours | a `Colour` on each nation, in the game document | a nation's colour is part of its identity, like in Paradox games, so it's data. Generated so bordering nations never look alike | colours picked by the page |
| Hosting (planned) | Azure App Service, free tier | built for .NET, no Docker needed | Render (sleeps when idle), GitHub Pages (no server) |

---

## Planned: the formula language

Decided, being built. The language itself is defined in docs/engineSpec.md §2: a formula is a Python expression, plus `@Kind` and `prev.base`. This section keeps why, and the order it is built in.

**Why Python.** The AI writes formulas, so whatever a model writes from habit must mean what it expects. The spec used to mix C# and Python, with two silent traps: `%` took C#'s sign (`-7 % 3` was `-1`, where Python gives `2`), and `not` took C#'s precedence (`not a == b` read as `(not a) == b`). Taking Python's meaning along with its syntax removes both. Two departures: nothing raises (division by zero, an index out of range and a missing name each give an answer and log), and it is strictly typed, since every value declares its type. Conditions are bools, `and`/`or` return a bool rather than an operand, and types are checked at load. C# was considered for its typing and rejected: its habits clash with the spec in bigger ways (`7 / 2` is `3` between ints, a bool cannot be multiplied, no random an expression can call).

**The rule that keeps it Python: everything this language accepts is valid Python syntax**, though not always with Python's result, since our rules differ where Python raises or is loose. `@Kind` is the one exception still to settle. Types are spelt Python's way everywhere, the same in a value's `Type` and in a formula (`list[ref(province)]`), and anything whose type cannot be seen from what is written must write it: a list is created as `list[float]([0.5, 1])` or `list[float]()`, the way C# requires `new List<float>()`. So every list knows what it holds, even when empty.

**The problem with `self`.** The spec defined `self` three different ways: "the holder the expression belongs to" (§14), the actor or province carrying the institution (§9.4), and "only ever the actor" (§12.1). Values can sit on any holder (actor, province, world, institution, entity, modifier, contract), so "what is `self`?" had no single answer.

**The decision.** A formula moves through the tree with named steps instead:

| written | means |
|---|---|
| `@Province` | go up to the nearest containing node of that kind. Built for `@Province`, `@Actor` and `@Entity`; `@World` and `@Institution` are refused, since `world.…` and a sibling's own name already reach what they would |
| `.name` | go down to the child with that name |
| bare `growth` | a sibling: same holder, same values |
| `world.…`, `provinces.…`, `actors.…` | start from the root |
| `prev.base` | this value's own last figure |

Steps chain, so a formula can go up, down, and up again: `@Province.institution_military.manpower`. A step that finds nothing is refused by the type check when the game is created, so during a tick every step finds something. The one exception still to design is a ref to something destroyed in play (an army killed in battle): it was valid when checked, and no earlier step could catch it.

**Institution templates are the schema (built).** A ref names a different holder each turn, so the type check cannot look at the holder itself to know what `p.institution_geography.neighbors` is. The templates answer instead, keeping everything as fixed as a direct path:

- **One template per institution**, in the document's top-level `Institution` block, used on any holder (actor, province, world). It declares every value an instance may carry, each with its `Type` and a `calculated_value`.
- **An instance needs its template.** An institution with no template, or a value its template does not declare, is refused at load, so a misspelt name can never be read.
- **An instance carries any of the template's values, not necessarily all.** Adding a value to the game means adding it to one template; no instance has to change.
- **Every value an instance carries keeps its `Type`**, which helps both the AI reading the document and the interpreter, and must equal the template's: a mismatch is refused at load.
- **Reading a value a holder does not carry** — the value, or its whole institution, is absent — gives the template's `calculated_value`. The answer is the scenario's choice, fixed at load; the engine never invents one. This replaces the spec's "type default" (§3) and its late binding (§6), which let a holder lack a value with nothing declaring what it would have been.
- **Stepping through a ref reads the template**, never the holder, for the type.

**Built in slices.** The chain is in place: tokens (`TokenReader`), the tree (`SyntaxTreeBuilder`, covering the whole syntax) and the walk (`FormulaEvaluator`), with the type check (`FormulaTypeChecker`) run when a game is created. A slice adds one group of the language across everything it needs at once: the data that holds its values, its type rule and its evaluation. Each slice starts from a real formula in `europe.json` that the game cannot run yet, and is done when the game runs it.

1. **(done) Bools.** Comparisons (chained), `and`, `or`, `not`, `True`, `False` and `a if c else b`. A bool only does logic: it never takes part in arithmetic or ordering, and `==` needs the same type on both sides (§2). The first formula: Andorra's (`ad_06`) growth, `0.5 if gdp < 25 else 0.25`. Its gdp starts at 23 and grows 0.5% a turn, so its gdp crosses 25 at turn 17 and its growth reads 0.25 from turn 18; the other 384 provinces stay at `0.5` to compare against. This slice also brings the type check (below), with two types: number and bool.
2. **(done) Values that hold a province, and lists.** In two parts.
   - **(done) Part 1, values that hold a province.** A value stores the `Result` its formula gave (a number, a bool or a province), `ref(province)` is a type, `provinces.be_wlx` names a province, and `==` compares two provinces. An entity's `Location` is a value. The first formula: the Belgian army's location, `provinces.be_wlx if prev.base == provinces.be_vwv else provinces.be_vwv`, so it moves between Flemish and Walloon every turn.
   - **(done) Part 2, lists.** In three steps:
     - **(done) 2a, lists as data.** `list[...]` is a type and `ListResult` a result, read from and written to a JSON array. The first list is `europe.json`'s borders: each province's `institution_geography.neighbors`, an ordinary `list[ref(province)]` value with the formula `prev.base`, so it carries over unchanged. Borders are the scenario's data, not part of a province: the engine has no notion of them.
     - **(done) 2c, list operations.** `list[T](...)` to write a list (a bare `[a, b]` only as its argument), `xs[i]` (negative counts from the end; truncated toward zero, until 4a made an index an `int`; clamped and logged past either end), `len`, `in`/`not in`. A `ListResult` carries its element type, from the declared `Type` or from the `T` written in the formula. Every type gets a default (`0`, `False`, an empty list of the same element type, and `nowhere` for a province: an id naming no province, which carries no institution, so every value read on it gives its template's figure). Indexing an empty list gives its element type's default and logs: the one case no template can answer.
     - **(done) Institution templates** (above): the top-level `Institution` block becomes the schema, instances are checked against it, and a value a holder does not carry reads as its template's figure. The world's `technology` gets its template.
     - **(done) 2b, stepping through a ref** (`prev.base.institution_geography.neighbors`). A chain is tried as a path first; if that fails and it reads `<something giving a province>.<institution>.<value>`, the type comes from the template and the value is read on the province, or on its template when it does not carry it (`nowhere` never does). The Belgian army's location is now `prev.base.institution_geography.neighbors[1] if len(prev.base.institution_geography.neighbors) > 0 else prev.base`, so it walks: Flemish, Pas-de-Calais, Walloon, Nordrhein-Westfalen, Hessen, Bayern, Tirol, Steiermark, then back and forth with Oberösterreich.
   - `choice` comes after, with the random machinery (a seed and the hash in §2).
3. **(done) Comprehensions, reducers and `key=lambda`**, in three steps: (a) comprehensions, the `provinces` root and the reducers (first formula: the world's `statistics.total_gdp`, `sum(p.institution_economy_province.gdp for p in provinces)`, equal to a hand-made sum on every turn); (b) `min`/`max` with `key=lambda`, so the Belgian army walks to its richest neighbour, `max(prev.base.institution_geography.neighbors, key=lambda p: p.institution_economy_province.gdp)`: Flemish, Walloon, then back and forth between Nordrhein-Westfalen and Niedersachsen; (c) actors as refs: `ref(actor)`, `actors.bel`, the `actors` root, and a province's `owner` as `p.owner` (second formula: `statistics.belgian_provinces`, `len(p for p in provinces if p.owner == actors.bel)`, which gives 2). The type check and the evaluator take a scope (game state, value, local names) instead of loose arguments.
4. **(done) `@Kind`, and the rest of §2's function set**, in six steps: (a) `int` as a type of its own, with Python's rules (`+ - * // %` of ints stay ints, `/` and `**` give a float, an int widens to a float but never the reverse, an index must be an int), and `//`, `%`, `**` evaluated; (b) `abs`, `sign`, `round`, `int`, `clamp`, and `min`/`max` of two numbers or more; (c) `@Province` and `@Actor`, stepping into an actor's institutions, and every nation's `institution_nation.gdp`, `sum(p.institution_economy_province.gdp for p in provinces if p.owner == @Actor)`, equal to a hand-made sum for all 55; (d) entities get institutions, with `ref(entity)`, `@Entity`, the `entities` root, and `e.location`, `e.owner` (the army's `institution_army.wealth_here`, `@Entity.location.institution_economy_province.gdp`, matches the province it stood on every turn); (e) chance: `random()`, `uniform`, `randint`, `choice`, each a hash of the document's `Seed`, the value's path, the turn, the call's position and the local names, so the army now walks to a random neighbour, the same walk on every run of one seed; (f) `str` values and text, `hasattr` (does the holder itself carry a declared name) and `flatten`. Not done: tags and `get(tag)`, which need tag declarations in the document.
5. **(done) Functions, with statements and bounded loops** (engineSpec.md §2, Functions): a typed Python `def` in the document's `Functions` block, with locals, `for x in xs` and `for i in range(n)`, `if`/`elif`/`else`, `break`, `continue`, `xs.append(...)`, `xs[i] = ...` and `return`; checked when a game is created (types, a `return` last, no `while`, no recursion) and run with a budget of 100,000 steps per call. Its first use is the scenario's own `next_step(start, goal)`, a breadth-first search over `institution_geography.neighbors` whose routes match an independent search on every one tried (4 steps to Bayern, 12 to Moscow, 15 to Finland, 11 to Cádiz). With it, a French army in Centre-Val de Loire picks a random French province, walks there along the shortest route, a step each time its `progress` (`speed / crossing_cost` a turn) reaches 1, and picks again on arrival, or when no route reaches its pick (Corse).

**The type check runs when a game is created.** Every formula's tree is built once and checked against each value's own declared `Type` (`int`, `float`, `bool`, `str`, the three refs, and `list[...]` of whatever is inside); a name's type is read from the value it points at, and a formula's type must be exactly its value's, except that an `int` fits a `float`. A document with a type error is refused, listing every problem, the same way a document whose provinces don't match the map is refused. Each tick then rebuilds the trees and evaluates them without repeating the check.

**How the references will be built (not built).** For now `@Kind` finds its holder from the value's path, and each class of the game state finds its own step (`FindValue`), which has been enough. The plan, kept for when it is not: every node (game state, actor, province, world, institution, value) implements one interface: `Parent` (the node that contains it, null at the top), `Kind` (what `@` checks) and `FindChild(name)` (one step down). The walk lives in one place, using only those three. `Parent` is `[JsonIgnore]` (it would loop forever when serialised) and is wired by the game state after every load and `Copy()`, replacing `AssignPaths`; a value's path can then be computed from its parents instead of stored.

**Rejected.**
- `self`: undefined, as above.
- `../` (count levels up): reaches everything `@` does, but `../../x` means whatever happens to be two levels up today, and silently changes meaning when the tree changes shape.
- `/Province` as the symbol: `/` is already division.
- `as … where … apply` pipelines: invented syntax. Python's comprehensions do the same job and are what models already write.
- `if(c, a, b)`: replaced by Python's `a if c else b`, so there is one style.
- `highest(…)` / `lowest(…)` to pick an element: there is no Python-shaped way to name the element being compared. `max(xs, key=lambda p: …)` is Python's own.
- Pathfinding built into the engine (`next_step(from, to, neighbors=lambda p: …)`): exact and light, but the one place the engine would search a graph; a scenario function with bounded loops does the same and is ordinary Python.
- A route table computed offline by the map tool (for each province, the next step towards every other): only data, but about 148,000 entries copied every tick, and silently stale once a border changes, since no formula could recompute it.
- Walking greedily towards a position (each step to the neighbour nearest the target): needs nothing new, but gets stuck behind coasts, lakes and bays.
- Running formulas in Python's own interpreter: it would replace only the evaluator, the simplest part. The type check and the names would still be ours, Python raises where we must answer (`1/0`, an index past the end) and is loose where we are strict (`True + 1`, `3 and 5`), and a formula written by an AI cannot be safely sandboxed in Python (`__import__('os')`, `range(10**12)`).
- An untyped empty list `[]`, with a placeholder (`DefaultResult`) standing in for "the default of whatever type is expected": it works, but makes one result stand for every type. Writing the type where the list is created, as C# does, makes every result exactly its type.
- `None`: every type already has its own empty figure (`0`, `False`, `""`, an empty list, `nowhere`, `nobody`, `nothing`), so it has nothing to do. Giving it a type would either let every value be `None`, with checks everywhere, or bring back the `DefaultResult` above. It stays a reserved word, and a formula writing it is refused with that list.
- The spec's ban on indexing lists: it guarded against lists whose order nobody could predict. Sorting every set by id, and composing modifiers by instance id, fixes the order instead.
- `adjacent(p)` as a function, or borders built into provinces: the engine would then have to know what a border is. As an ordinary value declared by the scenario, borders need no mechanism of their own, a scenario without them declares none, and they can change in play (a bridge, a closed pass).

**Reviewed after slices 4 and 5** (built in one long run without the user, then reviewed on 2026-11-22).

Kept as built:
- An index must be an `int`; a float is turned into one with `int(x)`.
- `clamp(x, low, high)` with `low` above `high` gives `low`: a badly made clamp is the scenario's problem, as long as the answer is a real number.
- `@World` and `@Institution` are refused, so there is one way to write each thing. `@Actor` on an army's value is the army's owner.
- `nobody` is the default actor, and replaces the `empty` actor engineSpec.md §6 planned for unowned land. `nothing` is the default entity.
- The text type is spelt `str`, Python's way.
- The document should always carry its `Seed`; one left out reads as 0.
- Every list has a known type, always: `choice`, and `min`/`max` with `key=`, take only typed lists.
- `hasattr` answers whether the holder itself carries the value.
- In functions: a local lives in its block (stricter than Python, to keep the AI's code simple); `break`, `continue` and a `return` last are kept; the budget of 100,000 steps per call is kept.
- Changed after review: `**` takes an `int` exponent, so `int ** int` is an int and a negative exponent gives 0 and logs (a function giving imaginary numbers explicitly may come much later); `xs[i] = item` past the end pads the list with defaults, up to 1,000, and before the start changes nothing, both logged; a list is given a second name only by an open copy, `ys = list[T](xs)`, `ys = xs` being refused; and wherever else Python would share a list (a list put into a list, a parameter's or a loop item's list changed or returned), it is refused until copied openly, so every function accepted gives Python's answer.
- Lists are values, never shared references: everything the AI reads must be visible where it reads it, and a hidden second name for the same list is not.
- In `europe.json`: the French army, `crossing_cost` on the template, and picking again when no route exists.

Chance keeps no counter: a function's draws are placed under the call that ran it instead (engineSpec.md §2 Chance). The AI will need debugging tools, and explicit instructions on what the language does and does not accept, where it differs from Python. The army's route is checked by trace, not shown on the page, as the user prefers. The tests are built (docs/testing.md).

**Found while writing the tests, fixed since.** Dividing by zero (`/`, `//`, `%`) now logs the figure it gives. A formula or a function line that cannot be read is refused with its reason (`"1 +" at 3: expected a value, found the end of the formula`), instead of only "cannot be read". Inside a function, a name the function never assigns (a sibling such as `growth`) is told that a function sits on no holder, while a local read outside its block keeps the block message. Every problem and notice of a function has one shape, the same as a formula's: `functions.X line N: "text" at P: reason`, or `functions.X: reason` for the whole function. What is left is going through every refusal message for clarity, with the debugging tools for the AI.

**Not built yet.** Tags and `get(tag)` (the document declares no tags); `p.entities` (written `e for e in entities if e.location == p` for now); reading `id`, `name` and `type` on a holder; `dict[K, V]`; `==` between two lists and `in` on a list of lists; re-checking a formula after a write (no writes exist yet); the AI writing functions during play; showing actor and entity institutions on the page.

**Not checked yet.** The French army was seen moving on the page, but nothing on the page shows its destination or route, so whether it follows the shortest route cannot be seen there. The "Nowhere" button and the new institutions in the province panel are unseen. A second copy of the server, started from a build folder on port 5058 for a smoke test, answered 404 on `/` while the API worked; most likely because it ran from the wrong folder, not investigated. The map scripts in `tools/map/` were edited to write neighbours into the geography institution, but never run.

**How it was checked.** After every step: the 771 figures the game had before slice 4 stayed identical over 21 ticks; probe formulas were answered or refused as expected, none crashing; hand-made sums matched (the world's total gdp, all 55 nations' gdp, 30 French provinces, Russia the most with 51); `next_step`'s routes matched a separate search in JavaScript; chance drew an average of 0.48 and 64 sixes in 385 `randint(1, 6)`. These checks now run on their own as the tests (docs/testing.md), each answer worked out by hand first. The probe tools they came from stay, uncommitted, in `scratch/languageProbes/` (its README says how to run them), for trying a formula quickly.

---

## Steps

1. **(done)** the server hands out `wwwroot/index.html`
2. **(done)** Leaflet map drawing the country shapes from `provinces.geojson`
3. **(done)** each province coloured by its owner, read from `europe.json`
4. online on Azure, and the link is shared

After milestone 1:

5. **(done)** the page reads the game state instead of the game document: `sampleGameState.json`, the validator, and the join into `Game`. The page no longer reads `europe.json`
6. **(done)** clicking a province shows a side panel, and clicking the sea hides it (it starts hidden): its name, owner (with a colour swatch), and one collapsible block per institution with one row per value (name, figure, and description when it has one). Built by cloning `<template>`s; a generic renderer, so a new institution needs no page code
7. **(done)** the server loads `europe.json` at startup, refuses to start if its province ids don't match the map, serves the game state at `GET /api/game`, and runs a tick on `POST /api/game`: every value's formula is recalculated from the previous state, and the turn goes up by one
8. **(done)** the page reads `GET /api/game` instead of `sampleGameState.json`: its schema and join follow the game document's shape, and a Next turn button runs a tick and redraws, keeping the selected province and its open blocks
9. **(done)** each tab plays its own game: `POST /api/game` creates one and sends its token, the page keeps it in `sessionStorage` and sends it on every call, and a game unused for 30 minutes is dropped (the page then starts a new one)
10. **(done)** entities: each actor's `Entity` entries are loaded and checked (every location is a province), and drawn as a clickable dot in the owner's colour. The side panel shows either a province, with an Entities dropdown, or an entity, with its owner and a button to its location. They now come and go: a nation raises armies from a template (`Creates`), an army takes an undefended province, and one whose `Destroyed_when` holds is removed. Between two turns, a dot slides to its entity's new province
11. the formula language (docs/engineSpec.md §2), so entities can move on their own. Built in slices (Planned above): the chain of tokens, tree and walk, the type check at game creation, bools, values that hold a province, lists, templates, stepping through a ref, comprehensions, reducers, lambdas, actors, `@Kind`, int, chance and text are **(done)**, and the Belgian army walks on its own to a random neighbour; functions with statements and bounded loops are **(done)** too, and a French army walks along the shortest route to where the player sends it; the language is covered by tests (docs/testing.md); next is actions (step 12)
12. clicks become actions, and the server decides. The server part and a first page part are **(done)**: an Actions block where each choice is typed. Next: picking a choice by name or by a click on the map
13. the engine goes behind the server (docs/engineSpec.md)
14. the server pushes the new game state to every open page (SignalR) each time the engine stops

---

## Running It

First time only: run `npm install` in `PaxServer/`. It downloads TypeScript and the type definitions.

From `PaxServer/`, run `dotnet watch`. It opens the page at `http://localhost:5056`.

TypeScript is compiled two ways, both reading the same `tsconfig.json`:
- **while editing:** VS Code starts the "TypeScript on save" task when the folder opens (allow automatic tasks the first time). Each save rewrites the matching `.js` file in `wwwroot/`, and `dotnet watch` refreshes the browser. `dotnet watch` alone never recompiles `.ts` files, which is why the task exists
- **on build and publish:** the `Microsoft.TypeScript.MSBuild` package compiles and type-checks. A type error fails the build, so broken TypeScript can't be deployed

Versions: the build package is 7.0.1 and npm's TypeScript is 7.0.2, because npm has no 7.0.1.

- the `dotnet new web` template doesn't create `wwwroot/`. It was made by hand
- `dotnet watch` doesn't pick up changes to the setup in `Program.cs`, and sometimes misses new files. **Ctrl+R** in its terminal restarts it
- if the page looks stale, **Ctrl+F5** in the browser
- if a code change seems to do nothing, open the matching `.js` in `wwwroot/`: if your change isn't there, the "TypeScript on save" task isn't running (Terminal → Run Task…). The browser only ever runs the `.js`
- errors inside a click handler don't reach the red box; they only show in the browser console (F12)
- adding a library: `npm install` it for the compiler, and add it to an import map in `index.html` for the browser (there is none now), with the same version
- trying the API without the page: `curl -X POST http://localhost:5056/api/game` creates a game and prints its token, `curl http://localhost:5056/api/game/{token}` shows its game view (no formulas: those are only in `europe.json`), `curl -X POST http://localhost:5056/api/game/{token}/tick` runs a tick. A formula that can't be read is printed in the `dotnet watch` terminal
- the tests: `dotnet test` from `tests/PaxServer.Tests/`, about 20 seconds. They build on their own, so they run while the server is running
- notices (what the engine answered instead of failing) are printed in the server's terminal and kept in `PaxServer/notices.log`, emptied each time the server starts
- restarting the server drops every game: nothing is saved yet. Open tabs get a 404 and start a new game from `europe.json`

---

## Deploying

`.github/workflows/deploy.yml` builds the site on GitHub and sends it to Azure App Service.

- **every push and pull request:** `npm ci`, then `dotnet publish`. This compiles the TypeScript, so a type error turns the run red
- **every push, to any branch:** the published folder is then deployed to Azure. There is one server, the dev one, and it runs whichever branch was pushed last. A pull request builds but does not deploy
- **why GitHub builds it:** `wwwroot/*.js` is in `.gitignore`, so the repo alone holds no JavaScript. A deploy that doesn't compile first serves a page without code
- **setup:** the app name is `AZURE_WEBAPP_NAME` in the workflow, and the secret `AZURE_WEBAPP_PUBLISH_PROFILE` (the App Service's downloaded publish profile) is in the repo's Actions secrets
- **one deployer only:** if Deployment Center in the Azure portal also deploys from the repo, disable it
- the App Service must run .NET 10

---

## Keeping This Current

When a step lands, update the Files and Steps tables. Write decisions down after they're made, not before.
