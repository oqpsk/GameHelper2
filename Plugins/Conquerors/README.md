# Conquerors

Enable **Conquerors** in GameHelper's plugin list. Select or hover a battle on the world
map, then open your army. If no reserves have loaded yet, open the army panel
once. The planner uses the last selected battle while you arrange troops.
**Lock enemy** keeps that opponent when you browse other fights. Unlock to
follow the selected fight again. Leaving the world map clears the selection.

With a controller, select a battle on the world map, then open the army panel
to load your reserves. Only your army and reserve cards count. Commander armies
are excluded. Set counts in game. Switching input modes clears the old plan,
so select the battle again if the game closes its map. The overlay is read-only.
Use the mouse for the plugin settings and manual overrides.

The enemy table lists the front row first (row I, at the bottom of the
in-game enemy panel). Both rows run left to right as seen on screen. The
second table shows the suggested army. A green border means a stack is in
the right slot. A stack that belongs elsewhere shows its destination at the
top right, just like a highlighted reserve card. Columns count from one on
the left. Empty slots and slots occupied by troops outside the suggested
army show which troop belongs there.
Card labels are read-only and do not move troops or start fights.

The planner reads the mission grid before combat, including 2×2 and 2×3
campaign battles. When the mission requires siege, the planner reserves
**Back 2** for Menacing Ritual Site and its endgame variant, and **Back 3**
for other siege missions. Unavailable columns and the reserved slot do not
contribute to usable power. Troops currently in those slots remain candidates
for other positions. The world map does not show whether you have placed
the siege card on the Battlefield.

## Strategy

New and pre-upgrade profiles start with **Edge tanks** and automatic lane selection. You can change the strategy in the planner or plugin settings. The selection persists with the plugin settings.
All modes reserve siege slots and keep ranged and thrown troops in the back.
If the threshold cannot be met that way, the planner allows the fewest necessary
ranged stacks in front. If even the strongest army falls short, it shows the deficit.

* **Edge tanks** deploys exactly two cards in the same outer column. Auto compares
  the two legal edges and prefers the right on a tie. Left and Right lock the lane.
  A reserved siege slot blocks that side. On keyboard, Shift-click to set the displayed counts.
  The search avoids exposing ranged troops when a melee front can qualify. It minimizes
  qualifying power, then favors effective life and a durable partner. The balance term
  assumes 60% front and 40% rear pressure. Enemy damage, resistances and defensive
  synergies adjust each soldier's life estimate. Missing stats use role averages.
  There is no extra budget. A shortfall never adds a third card.
* **Shift (beta 2.1)** recommends counts per card. Select the battle, open your full army, then
  Shift-click each card to set its displayed count. Recalculate after inventory changes.
  The plan stays fixed during transfers. The background search prefers a low qualifying total,
  then ranks formations by the sum of matchup efficiency times square root of deployed power
  per slot. This heuristic favors spreading power and uses the existing adjacency bonuses.
  At 0% this is the beta 1 strategy. With extra budget (default 5%, up to 20%),
  refine candidates using 14 simultaneous attrition steps under two targeting assumptions.
  Recalculate bonuses after losses, favor surviving power and protected rear troops,
  and prefer counts divisible by five. No player or siege damage is modeled.
  Each card can supply one slot. Neither the exact minimum nor victory is guaranteed.
* **Minimum** minimizes qualifying base power using whole stacks and optional empty slots.
* **Balanced** favors the combat score up to the required power plus the selected percentage (0–100%).
  If no combination fits, it shows the closest qualifying total found and a warning.
* **Maximum** favors the combat score with no budget. This also applies when the threshold is unavailable.

The minimum search prunes unreachable totals and repeated states. An exceptionally large
search can hit the work limit. A warning then indicates that the displayed total may be improved.
Combat ranking and placement use bounded search. No mode guarantees a win.

## Estimates

Reserve cards and all troops in the suggested army show two numbers in the top left.
The top number is the estimated **effective power** of the whole stack.
It turns green above base power, red below it and white when the rounded
values match.
The gray number below it is **base power**, matching the stack total in
the game tooltip (unit power times troop count).

The planner compares the suggested formation with that slot empty.
If the team score drops by 140 points when
you remove a stack, its card shows 140. This includes bonuses to allies.
For other reserves, the planner tries each legal slot as a replacement and
shows the best contribution over an empty slot.

Several stacks can benefit from the same bonus, so adding their numbers
can count that bonus twice. Usable, required and suggested army power
still use the game's base values.

Maximum starts with the strongest eligible stacks by power and tries swaps,
substitutions and gaps for Unleashed. It also tries grouping Vampiric stacks.
It preserves the required power when attainable. The search is bounded and
can miss combinations. Moving cards between army and reserve keeps the same
plan while the available stacks and enemy remain unchanged.

### Combat model

* Each side starts with base life, damage and the linked monster's attack
  duration (1.5 seconds if missing). We compare life and damage per second
  per point of power to typical melee, thrown or ranged values. We damp these
  ratios because the game already accounts for some of this in power.
* Both sides apply tag bonuses, damage types, resistances, vulnerabilities,
  ranged block, armour breaking, immunity, double hits and formation effects.
  Adjacent slots share an edge. Aligned allies share a row or column.
  We assume aligned enemies share a column and adjacent enemies face each
  other in the front row. Identical named auras apply once. Mixed elemental
  attacks split damage equally between their elements.
* A stack contributes power times a row factor times the square root of
  relative damage output times effective life. Opponents are weighted by
  power, with extra weight for the facing column and preferred targets.
  Ranged and thrown units favor the back. A unit's starting position is
  only a proxy for where it will end up fighting.
* Daze is modeled as 30% lost attack time in the facing lane and 10%
  elsewhere in the affected row. Unstoppable prevents it. Regeneration
  and leech add an estimated 20% and 15% effective life unless suppressed.
  Rebirth adds 75% when corpses are available. Corpse effects scale with
  enemy numbers and are discounted for the delay before the first kills.
  These estimates have no measured timing data behind them.

The ratings do not predict victory, exact damage, movement, or permanent
troop losses. Post-battle removal rules do not change the combat score.

## Patch checks

League-specific reads live in BattleReader.cs. Both selected and hovered
mission controllers point to ConquerorsMissions at +0x3F0. Check the siege
flag at +0x28 and the two grid dimensions at +0x41 and +0x45. Corrupted
Hamlet has a 2×2 grid with eight UI children. Check the army and reserve
slot counts, the enemy's row order including empty slots, and the total power
against a selected mission after an update. Portraits reference
ConquerorsTroopTypes rows. Their tags, properties and resistances are lists
of foreign rows whose first field is the internal ID. No offline export is
needed. Check the linked ConquerorsUnitTypes power against troop power,
and MonsterVarieties.AttackDuration if attack times look wrong. The game
supplies troop names in the client's language.

### Verifying a siege prediction

The world map and Battlefield expose different records. In 1.0, 24 of 53
ConquerorsMissions rows have the byte at +0x28 set. All 24 use a 2×4 grid.
Arid Reservoir has this flag, requires 395 power and costs 200 supplies.
No separate slot coordinates were identified in its world map row.

The internal mission ID at +0x00 identifies two exceptions. Back 2 was
observed in Menacing Ritual Site (`Conquerors_G3Q3_PictsRitual`). The
endgame prediction (`Conquerors_Picts_Ritual_Endgame`) is inferred from
the matching catapult position and orientation in both Act3_PictsRitual
battlefield graphs.

For comparison during preparation, follow the pointer at ServerData +0x28C0.
These are diagnostic offsets for the Battlefield screen only.

| Offset | Field | Arid Reservoir |
|---|---|---|
| +0x1E8, +0x1EC | Rows and columns (two int32 values) | 2, 4 |
| +0x290, +0x291 | Required row and column (two bytes) | 0, 1 |
| +0x292 | Siege required (byte) | 1 before and after placement |
| +0x3B0, +0x3B4 | Supplies and power required (two int32 values) | 200, 395 |
| +0x3B8 | Siege placed (byte) | Changed from 0 to 1 |

In the observed 2×4 formation, row 0 is the back and columns count from
the right starting at zero. The five deployed troop stacks confirmed that
(0, 1) corresponds to Back 3. The checkmark at GameUi[119][5][1][0][0][0]
became visible when +0x3B8 changed. An empty army card alone cannot identify
the required position. Compare these fields on another siege mission before
assuming the same position is universal.
