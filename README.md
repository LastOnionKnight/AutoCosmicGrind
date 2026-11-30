# Auto Cosmic Grind (`/acg`)

Autonomous gathering and lifestyle automation plugin for Dawntrail Cosmic Exploration in FINAL FANTASY XIV.

## Features
- **3D vnavmesh Pathfinding:** Full 3D pathfinding and flight routing to cosmic gathering nodes.
- **Node Scanner & Target Filter:** Proximity scanning with configurable item and node keyword filters.
- **Auto-Gathering Cycle:** Automated node interaction, slot extraction, and cadence throttling.
- **GP Optimization:** Automated GP ability rotations including King's Yield II, Blessed Harvest II, and Bountiful Yield.
- **Glasswork HUD & Telemetry:** Glasswork dashboard displaying nodes harvested, extraction count, navigation state, and real-time session telemetry.
- **Command:** `/acg` to toggle HUD or control via `/acg start`, `/acg stop`, `/acg status`.

## Architecture
- `AutoCosmicGrind.Plugin`: Dalamud entrypoint and command router.
- `AutoCosmicGrind.Core.GatheringStateMachine`: Master gathering state lifecycle.
- `AutoCosmicGrind.Core.GatheringNodeTracker`: Proximity node scanner and anti-stall blacklisting.
- `AutoCosmicGrind.Core.GatheringAddonHandler`: Addon `_Gathering` interaction and GP skill executor.
- `AutoCosmicGrind.UI.MainWindow`: Glasswork telemetry HUD.

Built with Dalamud API 15 (.NET 9 / .NET 10).
