using Godot;
using System;
using System.Collections.Generic;
using CrushDeluxe.Units;
using CrushDeluxe.Arena;
using CrushDeluxe.Core;

namespace CrushDeluxe.Input
{
	/// <summary>
	/// Translates player mouse input into game actions by running a state
	/// machine over InputState values.
	///
	/// Responsibilities:
	///   - Listens to TurnManager events to know when input is expected
	///   - On cell click: delegates to the correct handler for the current state
	///   - Queries ArenaGrid for reachable/valid cells and highlights them
	///   - Calls CombatResolver, BallManager, TurnManager as appropriate
	///   - Raises events for the HUD to display action menus and prompts
	///
	/// One instance handles the local human player. AI teams bypass this
	/// entirely and call TurnManager/ArenaGrid/CombatResolver directly.
	///
	/// Attach to a node in Arena.tscn. Wire references in the Inspector.
	/// </summary>
	public partial class PlayerInputHandler : Node
	{
		// ------------------------------------------------------------------ //
		//  Exports
		// ------------------------------------------------------------------ //

		[Export] public TurnManager TurnManager { get; set; }
		[Export] public BallManager BallManager { get; set; }
		[Export] public ArenaGrid ArenaGrid { get; set; }
		[Export] public GameManager GameManager { get; set; }

		/// <summary>
		/// The team index this handler controls. In a local single-player
		/// game this is typically 0; in hot-seat play it changes each turn.
		/// Set to -1 to control all three teams (debug / solo play).
		/// </summary>
		[Export] public int ControlledTeam { get; set; } = -1;

		// ------------------------------------------------------------------ //
		//  Events (consumed by HUD)
		// ------------------------------------------------------------------ //

		/// <summary>Input state changed — HUD should update highlights and menus.</summary>
		public event Action<InputState> StateChanged;

		/// <summary>A unit was selected — HUD should show action menu.</summary>
		public event Action<Unit> UnitSelected;

		/// <summary>A unit was deselected.</summary>
		public event Action UnitDeselected;

		/// <summary>
		/// Defender must choose: dodge or stand firm.
		/// HUD should show the dodge/stand prompt to the defending player.
		/// </summary>
		public event Action<Unit, Unit> DefenderDodgePrompt; // (attacker, defender)

		/// <summary>A check was fully resolved — HUD should show result.</summary>
		public event Action<CheckResult> CheckResolved;

		/// <summary>A move was completed.</summary>
		public event Action<Unit, Vector2I> MoveCompleted;

		/// <summary>Reachable cells updated — ArenaOverlay should redraw.</summary>
		public event Action<HashSet<Vector2I>> ReachableCellsChanged;

		/// <summary>Valid target cells updated (check/throw/dispenser).</summary>
		public event Action<HashSet<Vector2I>> TargetCellsChanged;

		// ------------------------------------------------------------------ //
		//  State
		// ------------------------------------------------------------------ //

		public InputState CurrentState { get; private set; } = InputState.Idle;

		/// <summary>The unit currently selected and being activated.</summary>
		public Unit ActiveUnit { get; private set; }

		// Pending check context — set when CheckPending → DefenderDodgePending
		private Unit _pendingAttacker;
		private Unit _pendingDefender;

		// Pending move context — set when a move is interrupted by a dodge prompt
		private List<Vector2I> _pendingMovePath;
		private int _pendingMoveStep;

		// Pending RF reactor — set when an RF reaction fires mid-move
		private Unit _pendingRFReactor;

		// ------------------------------------------------------------------ //
		//  Lifecycle
		// ------------------------------------------------------------------ //

		public override void _Ready()
		{
			TurnManager.UnitActivated += OnUnitActivated;
			TurnManager.UnitActivationEnded += OnUnitActivationEnded;
			TurnManager.TeamTurnStarted += OnTeamTurnStarted;
		}

		public override void _ExitTree()
		{
			TurnManager.UnitActivated -= OnUnitActivated;
			TurnManager.UnitActivationEnded -= OnUnitActivationEnded;
			TurnManager.TeamTurnStarted -= OnTeamTurnStarted;
		}

		// ------------------------------------------------------------------ //
		//  TurnManager Callbacks
		// ------------------------------------------------------------------ //

		private void OnTeamTurnStarted(int teamIndex)
		{
			TransitionTo(InputState.Idle);
		}

		private void OnUnitActivated(Unit unit)
		{
			// If TurnManager gave us a unit that's Stunned (skipped activation),
			// nothing to do — TurnManager handles that automatically.
			if (unit.Stats.CurrentAP == 0)
				return;

			// Only handle input for the controlled team.
			if (ControlledTeam != -1 && unit.TeamIndex != ControlledTeam)
				return;

			SelectUnit(unit);
		}

		private void OnUnitActivationEnded(Unit unit)
		{
			DeselectUnit();
			TransitionTo(InputState.Idle);
		}

		// ------------------------------------------------------------------ //
		//  Public: Cell Click Entry Point
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Called by the arena's input layer when the player clicks a grid cell.
		/// Routes to the correct handler based on current state.
		/// </summary>
		public void OnCellClicked(Vector2I cell)
		{
			switch (CurrentState)
			{
				case InputState.Idle:
					HandleIdleClick(cell);
					break;
				case InputState.UnitSelected:
					HandleUnitSelectedClick(cell);
					break;
				case InputState.MovePending:
					HandleMoveClick(cell);
					break;
				case InputState.JumpPending:
					HandleJumpClick(cell);
					break;
				case InputState.CheckPending:
					HandleCheckClick(cell);
					break;
				case InputState.ThrowPending:
					HandleThrowClick(cell);
					break;
				case InputState.DispenserPending:
					HandleDispenserClick(cell);
					break;
					// DodgePending and CheckResolutionPending are waiting for
					// UI button input, not cell clicks — handled by action methods.
			}
		}

		// ------------------------------------------------------------------ //
		//  Public: Action Menu Buttons
		// ------------------------------------------------------------------ //

		// ------------------------------------------------------------------ //
		//  Public: Dispenser Cell Registration (set by ArenaScene)
		// ------------------------------------------------------------------ //

		/// <summary>
		/// The set of all dispenser cells on the current arena.
		/// Populated by ArenaScene.ConfigureInputHandler() after all
		/// Dispenser nodes are collected. Resolves gap #4.
		/// </summary>
		public HashSet<Vector2I> DispenserCells { get; private set; } = new();

		/// <summary>Called by ArenaScene to provide the dispenser cell list.</summary>
		public void SetDispenserCells(HashSet<Vector2I> cells) =>
			DispenserCells = cells;

		// ------------------------------------------------------------------ //
		//  Public: Action Menu Buttons
		// ------------------------------------------------------------------ //

		/// <summary>Called by HUD when player presses the Move button.</summary>
		public void OnMovePressed()
		{
			if (CurrentState != InputState.UnitSelected) return;
			ShowWalkReachable();
			TransitionTo(InputState.MovePending);
		}

		/// <summary>Called by HUD when player presses the Jump button.</summary>
		public void OnJumpPressed()
		{
			if (CurrentState != InputState.UnitSelected) return;
			ShowJumpReachable();
			TransitionTo(InputState.JumpPending);
		}

		/// <summary>Called by HUD when player presses the Check button.</summary>
		public void OnCheckPressed()
		{
			if (CurrentState != InputState.UnitSelected) return;
			ShowCheckTargets();
			TransitionTo(InputState.CheckPending);
		}

		/// <summary>Called by HUD when player presses the Throw button.</summary>
		public void OnThrowPressed()
		{
			if (CurrentState != InputState.UnitSelected) return;
			if (!ActiveUnit.Stats.HasBall) return;
			ShowThrowTargets();
			TransitionTo(InputState.ThrowPending);
		}

		/// <summary>Called by HUD when player presses the Open Dispenser button.</summary>
		public void OnOpenDispenserPressed()
		{
			if (CurrentState != InputState.UnitSelected) return;
			ShowDispenserTargets();
			TransitionTo(InputState.DispenserPending);
		}

		/// <summary>Called by HUD when player presses the Pick Up Ball button.</summary>
		public void OnPickUpBallPressed()
		{
			if (CurrentState != InputState.UnitSelected) return;
			if (!BallManager.CanPickUpBall(ActiveUnit)) return;

			PickupResult result = BallManager.AttemptGroundPickup(ActiveUnit);
			ActiveUnit.SpendAP(1);

			ClearHighlights();

			if (ActiveUnit.Stats.CurrentAP == 0)
				TurnManager.EndUnitActivation();
			else
				TransitionTo(InputState.UnitSelected);
		}

		/// <summary>Called by HUD when player presses End Activation.</summary>
		public void OnEndActivationPressed()
		{
			if (ActiveUnit == null) return;
			TurnManager.EndUnitActivation();
		}

		/// <summary>Called by HUD when player presses End Team Turn Early.</summary>
		public void OnEndTurnPressed()
		{
			if (ActiveUnit != null)
				TurnManager.EndUnitActivation();
			TurnManager.EndTeamTurnEarly();
		}

		/// <summary>Called by HUD when player presses Cancel.</summary>
		public void OnCancelPressed()
		{
			switch (CurrentState)
			{
				case InputState.MovePending:
				case InputState.JumpPending:
				case InputState.CheckPending:
				case InputState.ThrowPending:
				case InputState.DispenserPending:
					ClearHighlights();
					TransitionTo(InputState.UnitSelected);
					break;
			}
		}

		/// <summary>
		/// Called by HUD when the defender chooses to attempt a dodge.
		/// Only valid in DefenderDodgePending state.
		/// </summary>
		public void OnDefenderChoosesDodge()
		{
			if (CurrentState != InputState.DefenderDodgePending) return;
			ResolveCheck(DodgeAttemptMode.AttemptDodge);
		}

		/// <summary>
		/// Called by HUD when the defender chooses to stand firm (no dodge).
		/// Only valid in DefenderDodgePending state.
		/// </summary>
		public void OnDefenderChoosesStandFirm()
		{
			if (CurrentState != InputState.DefenderDodgePending) return;
			ResolveCheck(DodgeAttemptMode.NoDodge);
		}

		// ------------------------------------------------------------------ //
		//  State Handlers
		// ------------------------------------------------------------------ //

		private void HandleIdleClick(Vector2I cell)
		{
			Unit occupant = ArenaGrid.GetOccupant(cell);
			if (occupant == null) return;

			// Only selectable if it's the active team's turn and unit can act.
			if (!TurnManager.CanActivate(occupant)) return;
			if (ControlledTeam != -1 && occupant.TeamIndex != ControlledTeam) return;

			TurnManager.ActivateUnit(occupant);
			// OnUnitActivated callback will call SelectUnit().
		}

		private void HandleUnitSelectedClick(Vector2I cell)
		{
			// Clicking the active unit again deselects.
			if (cell == ActiveUnit.GridPosition)
			{
				DeselectUnit();
				TransitionTo(InputState.Idle);
				return;
			}

			// Clicking another activatable friendly selects them instead.
			Unit occupant = ArenaGrid.GetOccupant(cell);
			if (occupant != null && TurnManager.CanActivate(occupant) &&
				occupant.TeamIndex == ActiveUnit.TeamIndex)
			{
				TurnManager.EndUnitActivation();
				TurnManager.ActivateUnit(occupant);
			}
		}

		private void HandleMoveClick(Vector2I destination)
		{
			// Validate the destination is in the walk-reachable set.
			var reachable = ArenaGrid.GetWalkReachable(
				ActiveUnit.GridPosition, ActiveUnit.Stats.CurrentAP);

			if (!reachable.Contains(destination))
				return;

			// Get the path and begin stepping through it.
			_pendingMovePath = ArenaGrid.GetWalkPath(ActiveUnit.GridPosition, destination);
			_pendingMoveStep = 0;

			ClearHighlights();
			ProcessNextMoveStep();
		}

		private void HandleJumpClick(Vector2I destination)
		{
			var reachable = ArenaGrid.GetJumpReachable(
				ActiveUnit.GridPosition, ActiveUnit.Stats.JP);

			if (!reachable.Contains(destination))
				return;

			ClearHighlights();
			ExecuteJump(destination);
		}

		private void HandleCheckClick(Vector2I cell)
		{
			Unit target = ArenaGrid.GetOccupant(cell);
			if (target == null || target.TeamIndex == ActiveUnit.TeamIndex) return;
			if (!IsAdjacent(ActiveUnit.GridPosition, cell)) return;

			ClearHighlights();
			_pendingAttacker = ActiveUnit;
			_pendingDefender = target;

			TransitionTo(InputState.DefenderDodgePending);
			DefenderDodgePrompt?.Invoke(_pendingAttacker, _pendingDefender);
		}

		private void HandleThrowClick(Vector2I targetCell)
		{
			if (!BallManager.CanThrow(ActiveUnit, targetCell)) return;

			ClearHighlights();
			ThrowResult result = BallManager.ResolveThrow(ActiveUnit, targetCell);
			ActiveUnit.SpendAP(1);

			// If the throw resolved a catch, record the event in GameManager.
			// (GameManager's event wiring handles this automatically via BallManager events.)

			if (ActiveUnit.Stats.CurrentAP == 0)
				TurnManager.EndUnitActivation();
			else
				TransitionTo(InputState.UnitSelected);
		}

		private void HandleDispenserClick(Vector2I cell)
		{
			if (!BallManager.CanOpenDispenser(ActiveUnit, cell)) return;

			ClearHighlights();

			float luckModifier = GetLuckModifier(ActiveUnit);
			DispenserResult result = BallManager.OpenDispenser(ActiveUnit, cell, luckModifier);

			ActiveUnit.SpendAP(1);

			// If the unit was KO'd by electrocution, TurnManager needs to know.
			if (!ActiveUnit.Stats.IsActive)
			{
				TurnManager.EndUnitActivation();
				return;
			}

			if (ActiveUnit.Stats.CurrentAP == 0)
				TurnManager.EndUnitActivation();
			else
				TransitionTo(InputState.UnitSelected);
		}

		// ------------------------------------------------------------------ //
		//  Movement Helpers
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Steps through the pending move path one tile at a time, pausing
		/// to resolve DG rolls when leaving threat zones, and RF reactions
		/// when entering cells adjacent to enemies.
		/// </summary>
		private void ProcessNextMoveStep()
		{
			if (_pendingMovePath == null || _pendingMoveStep >= _pendingMovePath.Count)
			{
				// Move complete.
				MoveCompleted?.Invoke(ActiveUnit, ActiveUnit.GridPosition);
				BallManager.CheckForScore(ActiveUnit);

				if (ActiveUnit.Stats.CurrentAP == 0)
					TurnManager.EndUnitActivation();
				else
					TransitionTo(InputState.UnitSelected);
				return;
			}

			Vector2I from = ActiveUnit.GridPosition;
			Vector2I to = _pendingMovePath[_pendingMoveStep];

			// --- DG roll: leaving a threat zone ---
			List<Unit> adjacentEnemies = ArenaGrid.GetAdjacentEnemies(from, ActiveUnit.TeamIndex);
			foreach (Unit enemy in adjacentEnemies)
			{
				// Each adjacent enemy gets a free check attempt if RF fires.
				if (CombatResolver.ResolveRFReaction(enemy, out _))
				{
					// RF reaction fires — pause movement, resolve as a check.
					// The moving unit is the "defender" here.
					_pendingRFReactor = enemy;
					_pendingAttacker = enemy;
					_pendingDefender = ActiveUnit;

					TransitionTo(InputState.DefenderDodgePending);
					DefenderDodgePrompt?.Invoke(enemy, ActiveUnit);
					return; // Wait for dodge decision before continuing.
				}
			}

			// --- Execute the step ---
			ActiveUnit.SpendAP(1);
			ArenaGrid.MoveUnit(ActiveUnit, to);
			_pendingMoveStep++;

			MoveCompleted?.Invoke(ActiveUnit, to);
			BallManager.CheckForScore(ActiveUnit);

			// Continue to next step.
			ProcessNextMoveStep();
		}

		private void ExecuteJump(Vector2I destination)
		{
			ActiveUnit.SpendAP(1);
			ArenaGrid.MoveUnit(ActiveUnit, destination);
			MoveCompleted?.Invoke(ActiveUnit, destination);
			BallManager.CheckForScore(ActiveUnit);

			if (ActiveUnit.Stats.CurrentAP == 0)
				TurnManager.EndUnitActivation();
			else
				TransitionTo(InputState.UnitSelected);
		}

		// ------------------------------------------------------------------ //
		//  Check Resolution
		// ------------------------------------------------------------------ //

		private void ResolveCheck(DodgeAttemptMode dodgeMode)
		{
			TransitionTo(InputState.CheckResolutionPending);

			CheckResult result = CombatResolver.ResolveCheck(
				_pendingAttacker, _pendingDefender, dodgeMode, ArenaGrid);

			CombatResolver.ApplyCheckResult(result, _pendingAttacker, _pendingDefender, ArenaGrid);

			// Record check events via GameManager (if it's wired to CombatResolver).
			// For now, emit directly so the HUD can display the result.
			CheckResolved?.Invoke(result);

			// Spend AP on the attacker for the check action.
			_pendingAttacker.SpendAP(1);

			bool wasRFReaction = _pendingRFReactor != null;
			_pendingAttacker = null;
			_pendingDefender = null;
			_pendingRFReactor = null;

			if (wasRFReaction)
			{
				// RF reaction interrupted a move — resume the move path.
				TransitionTo(InputState.MovePending);
				ProcessNextMoveStep();
			}
			else
			{
				if (ActiveUnit == null || !ActiveUnit.Stats.IsActive ||
					ActiveUnit.Stats.CurrentAP == 0)
					TurnManager.EndUnitActivation();
				else
					TransitionTo(InputState.UnitSelected);
			}
		}

		// ------------------------------------------------------------------ //
		//  Highlight Helpers
		// ------------------------------------------------------------------ //

		private void ShowWalkReachable()
		{
			var cells = ArenaGrid.GetWalkReachable(
				ActiveUnit.GridPosition, ActiveUnit.Stats.CurrentAP);
			ReachableCellsChanged?.Invoke(cells);
		}

		private void ShowJumpReachable()
		{
			bool canJumpOverPlayers = GetCanJumpOverPlayers(ActiveUnit);
			var cells = ArenaGrid.GetJumpReachable(
				ActiveUnit.GridPosition, ActiveUnit.Stats.JP, canJumpOverPlayers);
			ReachableCellsChanged?.Invoke(cells);
		}

		private void ShowCheckTargets()
		{
			var targets = new HashSet<Vector2I>();
			foreach (Vector2I neighbour in GetCardinalNeighbours(ActiveUnit.GridPosition))
			{
				Unit occupant = ArenaGrid.GetOccupant(neighbour);
				if (occupant != null && occupant.TeamIndex != ActiveUnit.TeamIndex &&
					occupant.Stats.IsActive)
					targets.Add(neighbour);
			}
			TargetCellsChanged?.Invoke(targets);
		}

		private void ShowThrowTargets()
		{
			var targets = new HashSet<Vector2I>();
			// Highlight all cells within throw range — BallManager.CanThrow
			// validates the final click.
			for (int x = -BallManager.MaxThrowRange; x <= BallManager.MaxThrowRange; x++)
				for (int y = -BallManager.MaxThrowRange; y <= BallManager.MaxThrowRange; y++)
				{
					Vector2I cell = ActiveUnit.GridPosition + new Vector2I(x, y);
					if (BallManager.CanThrow(ActiveUnit, cell))
						targets.Add(cell);
				}
			TargetCellsChanged?.Invoke(targets);
		}

		private void ShowDispenserTargets()
		{
			// Filter to dispensers that are interactable by the active unit.
			var targets = new HashSet<Vector2I>();
			foreach (Vector2I cell in DispenserCells)
				if (BallManager.CanOpenDispenser(ActiveUnit, cell))
					targets.Add(cell);
			TargetCellsChanged?.Invoke(targets);
		}

		private void ClearHighlights()
		{
			ReachableCellsChanged?.Invoke(new HashSet<Vector2I>());
			TargetCellsChanged?.Invoke(new HashSet<Vector2I>());
		}

		// ------------------------------------------------------------------ //
		//  Unit Selection
		// ------------------------------------------------------------------ //

		private void SelectUnit(Unit unit)
		{
			if (ActiveUnit != null)
				ActiveUnit.Deselect();

			ActiveUnit = unit;
			unit.Select();

			UnitSelected?.Invoke(unit);
			TransitionTo(InputState.UnitSelected);
		}

		private void DeselectUnit()
		{
			if (ActiveUnit == null) return;
			ActiveUnit.Deselect();
			ActiveUnit = null;
			UnitDeselected?.Invoke();
		}

		// ------------------------------------------------------------------ //
		//  State Transition
		// ------------------------------------------------------------------ //

		private void TransitionTo(InputState newState)
		{
			CurrentState = newState;
			StateChanged?.Invoke(newState);
		}

		// ------------------------------------------------------------------ //
		//  Species Trait Queries
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Returns the luck modifier for dispenser rolls.
		/// Hook for Lucky/Unlucky species traits — currently returns 0.
		/// Replace with skill/trait lookup once SkillRegistry is implemented.
		/// </summary>
		private static float GetLuckModifier(Unit unit) => 0f;

		/// <summary>
		/// Returns whether this unit's species can jump over upright players.
		/// Hook for species traits — currently returns false.
		/// </summary>
		private static bool GetCanJumpOverPlayers(Unit unit) => false;

		// ------------------------------------------------------------------ //
		//  Private Helpers
		// ------------------------------------------------------------------ //

		private static bool IsAdjacent(Vector2I a, Vector2I b) =>
			Mathf.Abs(a.X - b.X) + Mathf.Abs(a.Y - b.Y) == 1;

		private static IEnumerable<Vector2I> GetCardinalNeighbours(Vector2I cell)
		{
			yield return cell + Vector2I.Up;
			yield return cell + Vector2I.Down;
			yield return cell + Vector2I.Left;
			yield return cell + Vector2I.Right;
		}
	}
}
