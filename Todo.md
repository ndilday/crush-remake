Good idea to capture these now. Here's a full inventory of every gap, stub, and deferred decision flagged across all files:

---

### Combat & Resolution

**1. `CombatResolver` — no event recording for checks/injuries**
`CombatResolver` is static so it can't raise C# events directly. Check and injury events (`CheckAttempted`, `InjuryInflicted`, etc.) are never recorded in `MatchRecord`.
*Fix when:* Input handler layer is wired up. The call site in `PlayerInputHandler.ResolveCheck()` should record the events immediately after `ApplyCheckResult()` returns.

**2. `CombatResolver` — RF reaction threshold is a flat constant**
Currently `RF + 1d100 >= 50`. This is a reasonable default but may need tuning once playtesting begins.
*Fix when:* Playtesting / balancing pass.

**3. `CombatResolver` — `Glancing` outcome range**
The -20 to -6 band was added by assumption since your original spec only mentioned ≤ -20 and -5 to +5. Confirm whether this band should exist or whether attacker goes down on anything ≤ -6.
*Fix when:* Rules confirmation — can do immediately if you have an answer.

---

### Ball & Dispensers

**4. `PlayerInputHandler.ShowDispenserTargets()` — empty stub**
Returns an empty `HashSet` because `PlayerInputHandler` has no access to the dispenser cell list. Needs either a `DispenserCells` export property wired from the arena scene, or a `BallManager.GetUnopenedDispensers()` query method.
*Fix when:* Arena scene wiring (`Arena.tscn`).

**5. `BallManager` — `ScatterFrom()` falls back to origin**
If the scatter destination is occupied or out of bounds, the ball stays at the origin cell. This is a safe fallback but could feel odd visually. A more thorough implementation would try multiple directions before giving up.
*Fix when:* Polish pass / playtesting.

---

### Species Traits & Skills

**6. `PlayerInputHandler.GetLuckModifier()` — stub returning 0**
Lucky/Unlucky species traits that modify dispenser probability are not yet implemented. Currently always returns `0f`.
*Fix when:* `SkillRegistry` is implemented (post-league layer).

**7. `PlayerInputHandler.GetCanJumpOverPlayers()` — stub returning false**
Species trait allowing jumps over upright players is not yet implemented.
*Fix when:* `SkillRegistry` is implemented.

**8. `SpeciesData.InherentTraits` and `AvailableSkills` — string keys with no registry**
Both fields store strings that are intended to be looked up in a `SkillRegistry` at runtime, but `SkillRegistry` doesn't exist yet. Nothing validates or resolves these strings.
*Fix when:* After league layer — `SkillRegistry` is its own system.

---

### Input & UI

**9. `PlayerInputHandler` — no pick-up-ball action**
A unit standing on or adjacent to a loose ball needs an explicit "Pick Up Ball" action. There's no button or state for this yet.
*Fix when:* HUD (`ActionMenu.tscn`) is built — add a `OnPickUpBallPressed()` method and `PickupPending` state.

**10. `PlayerInputHandler` — no ball-drop-on-knockdown visual flow**
When a carrier is knocked down mid-check, `CombatResolver` drops the ball automatically, but the input handler has no state to handle a subsequent loose-ball situation that arises mid-activation for another unit.
*Fix when:* HUD and animation layer — the loose ball highlight needs to refresh after any check that causes a drop.

**11. `PlayerInputHandler` — AI teams bypass the handler entirely**
There's no AI controller yet. AI teams currently do nothing on their turn.
*Fix when:* After single-player match is working — AI is its own system.

**12. `PlayerInputHandler` — hot-seat multiplayer not wired**
`ControlledTeam` defaults to -1 (controls all teams) which works for solo testing, but hot-seat play needs `ControlledTeam` to change each turn.
*Fix when:* Arena scene wiring — `OnTeamTurnStarted` should update `ControlledTeam` for hot-seat mode.

---

### Scene Wiring

**13. `GoalZone.cs` — not yet written**
The visual node that listens to `ArenaGrid.GoalRevealed` and plays the reveal animation. Logic is already in `ArenaGrid`; this is purely a visual script.
*Fix when:* Arena scene building.

**14. `Arena.tscn` — not yet built**
The root arena scene tying `GameManager`, `TurnManager`, `BallManager`, `ArenaGrid`, `PlayerInputHandler`, and the HUD together. All the `[Export]` wiring happens here.
*Fix when:* Next major milestone after remaining scripts are written.

**15. `Dispenser.cs` — not yet written**
Scene script for dispenser nodes in the arena. Needs to register its cell with `BallManager` on `_Ready()` and play the open/electrocute animations.
*Fix when:* Arena scene building.

---

### Autoloads

**16. `GameState.cs` — not yet written**
Global singleton for cross-scene state (current match, league state, settings). Needed before scenes can communicate persistently.
*Fix when:* Before arena scene is built.

**17. `SaveManager.cs` — not yet written**
Handles serialisation of league state, roster, and match history to disk.
*Fix when:* League layer.

---

### League Layer

**18. `LeagueManager`, `Team`, `PlayerRoster` — all pending**
The full post-match persistence layer. Consumes `MatchRecord` from `GameManager.MatchEnded` to apply XP, record injuries, and update rosters.
*Fix when:* After single match is playable end-to-end.

**19. `MatchRecord` — `InjuryResult` on `MatchEvent` is a struct default for non-injury events**
`MatchEvent` stores `InjuryResult` as a non-nullable value type, so non-injury events carry a zeroed-out `InjuryResult`. This is harmless but slightly untidy — consider making it `InjuryResult?` nullable.
*Fix when:* Low priority — anytime before league layer consumes it.

---

### General / Architecture

**20. `ScoreToInjurySeverity` is duplicated**
Both `BallManager` and `CombatResolver` have identical private `ScoreToInjurySeverity` methods. Should be consolidated into a shared static utility.
*Fix when:* Any time — small refactor, low risk.

**21. `MatchResult` is referenced by both `MatchRecord` and `GameManager.EndMatch()`**
`EndMatch` currently takes a `MatchResult` but then immediately wraps it into a `MatchRecord`. The `MatchResult` could be built inside `MatchRecord` directly, removing the intermediate parameter.
*Fix when:* Low priority refactor — before league layer.

**22. Combat event recording gap in `GameManager`**
`GameManager` wires ball and turn events but not combat events, because `CombatResolver` is static. `CheckAttempted`, `InjuryInflicted`, `DefenderKnockedDown` etc. are never added to the event log.
*Fix when:* Same time as gap #1 — input handler wiring.

---

That's 22 gaps total. Roughly grouped by priority:

- **Do soon** (block a playable match): 4, 9, 13, 14, 15, 16
- **Do during arena wiring**: 1, 10, 12, 22
- **Do post-playable**: 6, 7, 8, 11, 17, 18
- **Low priority / polish**: 2, 3, 5, 19, 20, 21