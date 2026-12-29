# GTI Pirates! Trainer: technical documentation

This document describes how the trainer works and which game data it changes. It is for a developer who wants to maintain or extend the trainer. The user guide is in [guide.html](guide.html).

## Overview

The trainer is a Windows Forms app in C#. It reads and writes the memory of the running game with `ReadProcessMemory` and `WriteProcessMemory`. It does not change files of the game and does not inject a DLL.

| File | Contents |
|---|---|
| `GTI_PiratesTrainer.csproj` | Project file, target `net11.0-windows`, no packages |
| `Source\Game.cs` | Connection to the game, all addresses, all changes to the game |
| `Source\MainForm.cs` | Window, hotkeys, and the timer that repeats locks |

The list of functions comes from the Sid Meier's Pirates! Super Trainer v0.68 (2004). Its executable is lost, so all addresses were found again.

## Build

You need the .NET 11 SDK. The trainer must not run during the build, because Windows locks its executable.

1. Close the trainer.
2. Open a terminal in the `GTI_PiratesTrainer` folder.
3. Run `dotnet build -c Release`.

The result is `bin\Release\net11.0-windows\GTI_PiratesTrainer.exe`.

## Supported game version

The trainer supports the Steam version 1.0.2.0 (32-bit, built on 2006-08-15). The executable has no ASLR. It always loads at `0x400000`, so all addresses are fixed.

The code in the executable file appears to be packed. It is only readable in memory, after the game starts. `Game.TryAttach` therefore checks one instruction operand: the value at `0x461CE8` must be `0x869ACC`. If it is not, the trainer does not connect.

## How the trainer runs

A timer calls `MainForm.UpdateGame` every 100 ms. Each call does these steps:

1. Connect to the game, or drop the connection when the game is closed.
2. Register or remove the hotkeys.
3. Write the locked supplies.
4. Repeat the action of each checked `Hold` box.
5. Show the current game values in the window.

When the window opens, `MainForm.OnLoad` reads the tag of the latest GitHub release once. If that version is higher than `Version` in the project file, the lower right corner shows "Update available". Each release therefore needs a tag such as `v0.2.0` that matches `Version`. If the check fails, the trainer shows nothing.

`MainForm.cs` has a helper for each type of control:

| Helper | Use |
|---|---|
| `Button` | Does an action once |
| `Hold` | Repeats an action while the box is checked |
| `Switch` | Shows and changes an on/off state in the game |
| `PatchSwitch` | Applies or removes a code patch |
| `Choice` | Shows and changes a value from a list |
| `AddSupply` | Adds an amount to a number, with a lock |

The hotkeys use `RegisterHotKey`. They are only registered while the game has the focus. Otherwise the trainer would take Ctrl+C and Ctrl+V away from all other programs.

## Addresses

### Player

| Address | Type | Meaning |
|---|---|---|
| `0x869AB0` | int | Crew |
| `0x869AB4` | int | Gold |
| `0x869AB8` | int | Food |
| `0x869ABC` to `0x869AC8` | 4 × int | Luxuries, goods, spice, sugar |
| `0x869ACC` | int | Cannons |
| `0x869B14` | int | Personal wealth |
| `0x85A150` | int | Time since the start of the career, 6,000 per month. Ships, missions and towns also use it. |
| `0x7253B4` | int | Calendar year in which the career started |
| `0x85A140` | int | Years since the start of the career, calculated from the time. The age is this value + 18, and the calendar year is this value + the start year. |
| `0x85A158` | int | Difficulty, 0 (Apprentice) to 4 (Swashbuckler) |
| `0x8CA92C` | int | Speciality: 0 fencing, 1 gunnery, 2 navigation, 3 medicine, 4 wit and charm |
| `0x869A88` | 4 × short | Rank per nation: 0 none, 1 Letter of Marque, 2 to 9 Captain to Duke. Do not write a value above 9: the list of rank names ends there. |
| `0x869A78` | 4 × short | Standing per nation. A negative value is the price on your head in thousands of gold. |
| `0x869B20` | 17 × byte | Special items: 0 none, 1 normal, 2 upgraded |
| `0x869B34` | int | Specialists, one bit each, `0xFF` for all |
| `0x869B1C` | short | Lost relatives found, 4 for all |
| `0x869B1E` | short | Lost cities found, 4 for all |
| `0x869A76` | short | Months at sea, used for the mood of the crew |
| `0x861FF8` | int | Total plunder, used for the pirate top 10 |

The order of nations is Spain, England, France, Holland. The order of specialists, items, ranks, ship types and upgrades comes from `text.ini` in `Assets\Pak1.FPK`.

The trainer does not write these three values, because they control the calendar. "Set age" changes only the code that uses the age, see [Code patches](#code-patches). "Immortal" sets the age repeatedly, so that you do not grow older.

The mood of the crew is calculated in `0x404810`. With `x = months + difficulty - 4`, the game divides the gold per crew member by `x² / 4`. The mood is best when `x` is 0, so the trainer writes `4 - difficulty`. Gold still matters: a crew with too little gold per person stays unhappy.

### Relations between nations

`0x85A168` is a table of 8 × 8 int values: 1 is war, 0 is neutral, -1 is a peace treaty. Each pair is in the table twice, and the trainer writes both.

### Ship table

Each ship has a record of `0x45C` bytes. The flagship is the first record. `0x869AD0` (short) holds the number of ships in the fleet.

| Address (flagship) | Type | Meaning |
|---|---|---|
| `0x8142F8` | short | Ship type, -1 for an empty record |
| `0x814304`, `0x814308` | int | Position X and Y, map tile × 1,000,000 |
| `0x814310` | int | Speed, about knots × 100 - 50 |
| `0x814318` | short | Sail damage in percent |
| `0x81431A` | short | Hull damage in percent |
| `0x81431E`, `0x814320` | short | Crew and cannons of this ship |
| `0x814324` | short | Upgrades, one bit each, `0xFF` for all |

### Ship battle

Each ship in a battle has a record of `0x4A8` bytes. You are ship 0 and the enemies are ships 4 and 5. The records keep their last values after a battle.

| Address (ship 0) | Type | Meaning |
|---|---|---|
| `0x8BC478` | int | Speed |
| `0x8BC480`, `0x8BC484` | int | Cannons and crew |
| `0x8BC490` | int | Hull damage. The ship sinks from 100. |
| `0x8BC494` | int | Sail damage. An enemy strikes its colors from 100. |
| `0x8BC4A4` | int | Reload time that is left, 0 when the guns are ready |
| `0x8BC4CC` | int | Flags. The value `2` means that the ship takes part in the battle. |

### Duel and land battle

| Address | Type | Meaning |
|---|---|---|
| `0x72CD64` | int | Crew of the opponent in a duel. The code at `0x41F24B` ends the duel as a win when this is 0. |
| `0x8CA974` | int | Result of a land battle. A positive value is a win. |
| `0x8CA960` | int | Side that has the turn, 0 for you |
| `0x8CA95C` | int | Selected unit, -1 for none |
| `0x86EA04` | short | Moves that are left for a unit, one record of `0x14C` bytes per unit |

"Unlimited moves" sets the moves of the selected unit to 10 while the value is between 1 and 9. It does not change 0, because 0 ends the turn of the unit.

### Towns and sea map

`0x860B68` holds the position of the towns: X and Y as int, 32 bytes per town. `0x7B10A0` holds the sea map with one byte per tile, at `X × 0x125 + Y`. The value 0 is open sea.

Teleport searches outward from the town for a tile that has only open sea around it. Two towns use a different start point, because the nearest sea is not connected to the Caribbean. Gran Granada is on a lake, and Panama is on the Pacific coast.

## Code patches

These functions change code. For "Perfect dance" and "Rich shops", the data is on the stack or the heap and has no fixed address. For the age, the game uses the same value for the calendar. The trainer checks the bytes before it writes, and restores them when you close it. If the trainer crashes, the patches stay until the game is restarted. The window shows the actual state, so you can also switch them off after a new start of the trainer.

| Function | Address | Original | Patched | Effect |
|---|---|---|---|---|
| Set age, Immortal | `0x4048A7` | `A1 40 A1 85 00` | `E8 E7 FF FF FF` | Health uses the set age |
| Set age, Immortal | `0x443D9B` | `A1 40 A1 85 00` | `E8 F3 0A FC FF` | Status text shows the set age |
| Set age, Immortal | `0x456DD8` | `A1 40 A1 85 00` | `E8 B6 DA FA FF` | Retirement text shows the set age |
| Perfect dance | `0x41754C` | `0F 84 90 00 00 00` | `E9 91 00 00 00 90` | Every step counts as correct |
| Rich shops | `0x4DFF8C` | `7C 60` | `90 90` | Sell one: no check of the merchant's gold |
| Rich shops | `0x4DFFE1` | `29 55 10` | `90 90 90` | Sell one: the merchant loses no gold |
| Rich shops | `0x4DE0AB` | `7C 30` | `90 90` | Sell all: no check of the merchant's gold |
| Rich shops | `0x4DE0D2` | `29 55 10` | `90 90 90` | Sell all: the merchant loses no gold |

The three age patches call a function of 11 bytes that the trainer writes to `0x404893`, in unused bytes between two functions. It returns the years at `0x85A140` plus an offset, so you still grow older. This function stays in memory when you close the trainer, but nothing calls it then.

## How to find a new address

The game text is a good start point, because the code that prints a value also reads it.

1. Copy the memory of the main module to a file while the game runs. The module starts at `0x400000` and is `0x4F4000` bytes long.
2. Search the copy for a text such as `Wealth: @NUM gold`.
3. Search for the address of that text. The result is the instruction that uses it.
4. Disassemble the code before that instruction. The values for `@NUM` are pushed in reverse order.
5. Compare the value at the address with the value in the game.

In version 1.0.0.0, the addresses in the player block and the ship table are `0x2000` lower than in version 1.0.2.0. Other addresses can have a different offset, for example `0x2050`. Its executable is not packed, so you can disassemble it directly.

## Differences from the old trainer

| Old function | Now |
|---|---|
| Lock Max Zoom Out | Missing. The address is not known. |
| Sink ship hotkey (Ctrl+S) | Removed, because one wrong key would sink your ship. Use the button. |
| Teleport to 4 towns | Teleport to 44 towns, one hotkey for the selected town |
| Win Tavern Fight, Win Fiance Fight | One function, "Win duel" |
| Training mode | Protects the hull and the sails of the enemy, but not its crew and cannons |
| Dance bonus | Replaced by "Perfect dance" |

## Test status

The memory change of each function was checked against the running game, except "Sink flagship". On 2026-12-28, the user confirmed these functions in the game: supplies, repair, special items, ranks, specialists, sailing map, teleport and ship battle. On 2026-12-30, the user confirmed "Set age" on the status screen. The other functions still need a test in the game.
