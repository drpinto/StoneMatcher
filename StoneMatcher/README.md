# StoneMatcher (Rhino 8 plug-in)

Links scanned stones to rows in a stone-list CSV and stores the links inside the .3dm for later QA.

## Build
1. Open the folder in VS Code (C# Dev Kit) or Visual Studio.
2. `dotnet build -c Release`
3. Drag `bin/Release/net7.0/StoneMatcher.rhp` into Rhino (or install it with PluginManager).

## CSV format
Header row is optional. With a header, columns can be in any order and other columns are ignored:

| Column | Header names accepted | Notes |
|---|---|---|
| ID | ID, StoneID, SKU, Item, Name, Lot | Optional; auto `S001…` if missing |
| Shape | Shape, Cut | Used for depth presets |
| Length | Length, L, Diameter, Dia, Size | Required (mm) |
| Width | Width, W | Blank = same as Length (rounds) |
| Depth | Depth, D, Height, H | Blank = Width × shape preset % |
| Qty | Qty, Quantity, Count, Pcs | Expands to `ID-1, ID-2, …` |

Without a header the order is `ID, Shape, Length, Width, Depth`.
Depth presets are in `Core/DepthPresets.cs`. **The values are placeholders. Replace them with your standards.**

## Commands
| Command | What it does |
|---|---|
| `SM_ImportCsv` | Loads the CSV into the document (Replace or Append). |
| `SM_MatchScans` | Measures selected scans, orients them in place (table +Z, length along X), then matches them to open CSV entries. |
| `SM_Validate` | QA after reopening: finds missing links, re-measures every linked stone, flags out-of-tolerance stones and copied/orphan tags, and fixes object tags. |
| `SM_Report` | Prints the table and can export a CSV with the deltas. |
| `SM_Find` | Enter a CSV ID to select and zoom to the linked stone. |
| `SM_Unassign` | Unlinks the selected stones so they can be matched again. |
| `SM_SyncGems` | Each MatrixGold gem in the design (gvGem, gems on curve, pavé, etc.) uses up one available CSV stone of its size. |
| `SM_Inventory` | Shows stock for each size: Total, Scanned, Placed, Missing, Available, plus any gems that have no stone. |
| `SM_StonesPanel` | Opens the dockable **Stones** panel (see below). |
| `SM_InspectGem` | Prints the layer, block, user text, user data, and measurements for one object. Use it on a Matrix gem. |

Options on `SM_MatchScans` / `SM_Validate`:
- **ToleranceMM** (default 0.1). Saved in the document.
- **EstimatedDepth** Ignore/Check. Ignore means preset depths do not block a match.
- **Orient** Yes/No.
- **Reassign** Yes/No. Choose Yes to re-match stones that are already linked.

## Melee / MatrixGold gems (`SM_SyncGems`)
- Each run is a **full re-sync**. It returns every previous gem allocation to stock, then allocates again from the gems found now. Moving, deleting, or regenerating gems is handled automatically. Run it again after any gem change.
- **Source=Selected**: window-select every gem in the design. Gems you leave out go back to stock.
  **Source=Layer**: uses every object on layers whose name contains `LayerFilter`. The default filter "Gem" is an assumption. If your cutters are on a layer such as "Gem Cutters", change the filter.
- Matching uses **length and width only**. A gem's depth comes from the CAD gem library, not the real stone.
- **ToleranceMM** defaults to 0.02 for gems, so each gem takes its exact size. It is saved separately from the scan tolerance.
- **ShapeCheck** compares the outline fill so round and square shapes of the same mm size don't share stock. Round/oval is about 0.785. Princess, asscher, radiant, emerald, and baguette are 0.86 or more. Other shapes always pass.
- Gems that can't get a stone are tagged `NoStock`. They are listed under the shortfall section of `SM_Inventory`.
- **TagGems=Yes** adds Attribute User Text to the gems. It never changes their layer or name.
- Scanned stones are never used by gems, and gems never use scan matches.

## Stones panel (`SM_StonesPanel`)
A dockable live list of every CSV stone. Open it once and dock it like any Rhino panel. Rhino reopens it with your layout.
- **Colors** use a colorblind-safe blue / orange / white set. Every row also has a symbol, so state never depends on color alone. A legend sits under the summary.
- **Blue row, ●**: the linked object is in the document. That is either a MatrixGold gem (`Gem`) or a linked scan (`Scan`).
- **Orange row, ◐**: in the document but hidden. The object is hidden, or its layer (or a parent layer) is off. The *In document* column shows which, e.g. `Gem (hidden: layer 'Gems' off)`. The summary counts hidden stones, and the filter has a **Hidden** option.
- **White row, ○**: available.
- **Summary line**: how many stones are in the document (gems / scans) out of the total, and how many are still available.
- **Click a row** (Ctrl/Shift for several) to select that stone in Rhino. **Zoom to stone** frames it in the active viewport. Clicking a white row reports that the stone is not in the document. Clicking an orange row opens a **Hidden stones** dialog, because Rhino can't highlight hidden objects. The zoom still frames where the stone is.
- **Filter**: All / In document / Available. **Search** matches ID, shape, or size.
- **Sync gems** runs `SM_SyncGems`, so new or deleted GVGem stones are allocated. **Import CSV** runs `SM_ImportCsv`.
- The panel updates by itself after StoneMatcher commands, Undo/Redo, deleting objects, and switching or opening files. If you delete a gem, its row turns white right away and shows "Gem deleted" until the next Sync, which returns it to stock.
- The panel only reads the table. All changes go through commands, so they can be undone.

## Where the data lives
- **Document User Text** `StoneMatcher.Table`: the full table, saved in the .3dm. It contains IDs, CSV sizes, linked object IDs, measured sizes, status, and notes.
- **Attribute User Text on each stone**: `StoneMatcher.EntryId`, CSV and measured L×W×D, status, and note. The object name is set to the ID.
- **Layers**: `Stones::Matched` (green), `Stones::Review` (orange), `Stones::Unmatched` (red).

## Status meanings
- **Matched**: L, W, and checked D are all within tolerance of exactly one CSV size.
- **Review**: Matched, but another CSV size is also within tolerance (for example, 1.50 vs 1.55 at ±0.1).
- **NoMatch** (object only): Nothing fits. The note shows the nearest entry and its deltas.
- **OutOfTolerance / Missing**: Set by `SM_Validate`.
- **Placed**: Used by a MatrixGold gem (`SM_SyncGems`). **NoStock** (object only) means the gem has no stone available.

Stones with identical CSV sizes can be swapped with each other. The note shows how many identical entries there are. A scan cannot tell those stones apart.
