using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using CrushDeluxe.Units;

namespace CrushDeluxe.Core
{
	/// <summary>
	/// Manages the three-team turn sequence for a Crush Deluxe match.
	///
	/// Turn structure:
	///   Round
	///   └── Team turn (repeated for each of the 3 teams)
	///       └── Unit activation (one unit at a time, chosen by the active player)
	///           └── Actions (move, check, throw, etc.) spending AP until done
	///
	/// A round ends when all three teams have finished activating all their
	/// eligible units. Then a new round begins.
	///
	/// TurnManager does not resolve actions — it sequences who acts when and
	/// signals everyone else. CombatResolver, ArenaGrid, and BallManager
	/// handle the actual resolution.
	///
	/// Register as an Autoload, or attach to a persistent node in Arena.tscn.
	/// </summary>
	public partial class TurnManager : Node
	{
		// ------------------------------------------------------------------ //
		//  Constants
		// ------------------------------------------------------------------ //

		public const int TeamCount = 3;

		// ------------------------------------------------------------------ //
		//  Events
		// ------------------------------------------------------------------ //

		/// <summary>A new round has started.</summary>
		public event Action<int> RoundStarted;

		/// <summary>A team's turn has started.</summary>
		public event Action<int> TeamTurnStarted;

		/// <summary>A team's turn has ended.</summary>
		public event Action<int> TeamTurnEnded;

		/// <summary>A unit has been activated and is ready to receive actions.</summary>
		public event Action<Unit> UnitActivated;

		/// <summary>A unit's activation has ended.</summary>
		public event Action<Unit> UnitActivationEnded;

		/// <summary>A unit's activation was skipped because they are Stunned.</summary>
		public event Action<Unit> UnitActivationSkipped;

		/// <summary>All three teams have completed a full round.</summary>
		public event Action<int> RoundEnded;

		// ------------------------------------------------------------------ //
		//  State
		// ------------------------------------------------------------------ //

		/// <summary>Current round number, starting at 1.</summary>
		public int CurrentRound { get; private set; } = 0;

		/// <summary>Index of the team whose turn it currently is (0, 1, or 2).</summary>
		public int ActiveTeamIndex { get; private set; } = 0;

		/// <summary>The unit currently being activated, or null if between activations.</summary>
		public Unit ActiveUnit { get; private set; } = null;

		/// <summary>Whether the match is currently in progress.</summary>
		public bool IsMatchRunning { get; private set; } = false;

		// Rosters per team. Populated via RegisterTeam() before match start.
		private readonly List<Unit>[] _rosters = new List<Unit>[TeamCount]
		{
			new List<Unit>(),
			new List<Unit>(),
			new List<Unit>(),
		};

		// Tracks which teams have completed their turn this round.
		private readonly bool[] _teamTurnComplete = new bool[TeamCount];

		// Tracks which units have been activated this round, per team.
		private readonly HashSet<Unit>[] _activatedUnits = new HashSet<Unit>[TeamCount]
		{
			new HashSet<Unit>(),
			new HashSet<Unit>(),
			new HashSet<Unit>(),
		};

		// ------------------------------------------------------------------ //
		//  Setup
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Registers a team's roster before the match starts.
		/// Call once per team after all units are spawned and placed.
		/// </summary>
		public void RegisterTeam(int teamIndex, List<Unit> units)
		{
			AssertValidTeam(teamIndex);
			_rosters[teamIndex].Clear();
			_rosters[teamIndex].AddRange(units);
		}

		/// <summary>
		/// Starts the match. Call after all three teams are registered
		/// and units are placed on the grid.
		/// </summary>
		public void StartMatch()
		{
			IsMatchRunning = true;
			CurrentRound = 0;
			BeginRound();
		}

		/// <summary>
		/// Ends the match immediately (called by GameManager on score or
		/// time limit). Clears active state.
		/// </summary>
		public void EndMatch()
		{
			IsMatchRunning = false;
			ActiveUnit = null;
		}

		// ------------------------------------------------------------------ //
		//  Round Sequencing
		// ------------------------------------------------------------------ //

		private void BeginRound()
		{
			CurrentRound++;

			for (int i = 0; i < TeamCount; i++)
			{
				_teamTurnComplete[i] = false;
				_activatedUnits[i].Clear();
			}

			// Reset HasActivated on all units for the new round.
			for (int i = 0; i < TeamCount; i++)
				foreach (Unit unit in _rosters[i])
					unit.HasActivated = false;

			RoundStarted?.Invoke(CurrentRound);
			BeginTeamTurn(ActiveTeamIndex);
		}

		private void EndRound()
		{
			RoundEnded?.Invoke(CurrentRound);

			if (IsMatchRunning)
				BeginRound();
		}

		// ------------------------------------------------------------------ //
		//  Team Turn Sequencing
		// ------------------------------------------------------------------ //

		private void BeginTeamTurn(int teamIndex)
		{
			ActiveTeamIndex = teamIndex;
			TeamTurnStarted?.Invoke(teamIndex);

			// If this team has no eligible units at all, end their turn immediately.
			if (!HasEligibleUnits(teamIndex))
			{
				EndTeamTurn();
				return;
			}

			// Otherwise, wait for the player (or AI) to call ActivateUnit().
		}

		/// <summary>
		/// Called by the player's input handler (or AI) to select which unit
		/// to activate this turn. The unit must belong to the active team and
		/// must not have already activated this round.
		///
		/// Returns false and does nothing if the selection is invalid.
		/// </summary>
		public bool ActivateUnit(Unit unit)
		{
			if (!IsMatchRunning)
				return false;

			if (unit.TeamIndex != ActiveTeamIndex)
			{
				GD.PrintErr($"TurnManager.ActivateUnit: {unit.Stats.PlayerName} belongs to team {unit.TeamIndex}, not active team {ActiveTeamIndex}.");
				return false;
			}

			if (_activatedUnits[ActiveTeamIndex].Contains(unit))
			{
				GD.PrintErr($"TurnManager.ActivateUnit: {unit.Stats.PlayerName} has already activated this round.");
				return false;
			}

			if (!unit.Stats.IsActive)
			{
				GD.PrintErr($"TurnManager.ActivateUnit: {unit.Stats.PlayerName} is KO'd or dead.");
				return false;
			}

			ActiveUnit = unit;
			unit.BeginActivation();

			// Stunned units cannot act — their activation is skipped and
			// ProneState downgrades to KnockedDown (handled in BeginActivation).
			// We still mark them as activated so they don't get selected again.
			if (unit.Stats.CurrentAP == 0 && !unit.Stats.IsUpright)
			{
				_activatedUnits[ActiveTeamIndex].Add(unit);
				UnitActivationSkipped?.Invoke(unit);
				ActiveUnit = null;
				TryAutoEndTeamTurn();
				return true;
			}

			UnitActivated?.Invoke(unit);
			return true;
		}

		/// <summary>
		/// Called by the player's input handler (or AI) to end the currently
		/// active unit's activation, either because AP is exhausted or the
		/// player chooses to stop early.
		/// </summary>
		public void EndUnitActivation()
		{
			if (ActiveUnit == null)
				return;

			Unit unit = ActiveUnit;
			unit.EndActivation();
			_activatedUnits[ActiveTeamIndex].Add(unit);
			ActiveUnit = null;

			UnitActivationEnded?.Invoke(unit);
			TryAutoEndTeamTurn();
		}

		/// <summary>
		/// Called by the player's input handler (or AI) to voluntarily end
		/// the active team's turn even if activatable units remain.
		/// Any unactivated units simply do not act this round.
		///
		/// Cannot be called while a unit activation is in progress — the
		/// current unit must be ended first via EndUnitActivation().
		/// </summary>
		public bool EndTeamTurnEarly()
		{
			if (!IsMatchRunning)
				return false;

			if (ActiveUnit != null)
			{
				GD.PrintErr("TurnManager.EndTeamTurnEarly: cannot end team turn while a unit is still active. Call EndUnitActivation() first.");
				return false;
			}

			EndTeamTurn();
			return true;
		}

		private void EndTeamTurn()
		{
			_teamTurnComplete[ActiveTeamIndex] = true;
			TeamTurnEnded?.Invoke(ActiveTeamIndex);

			// Advance to the next team, wrapping around.
			int nextTeam = (ActiveTeamIndex + 1) % TeamCount;

			// Check if all teams have completed their turns this round.
			if (_teamTurnComplete.All(done => done))
			{
				EndRound();
				return;
			}

			BeginTeamTurn(nextTeam);
		}

		/// <summary>
		/// Ends the team's turn automatically if all eligible units have
		/// been activated.
		/// </summary>
		private void TryAutoEndTeamTurn()
		{
			if (!HasEligibleUnits(ActiveTeamIndex))
				EndTeamTurn();

			// Otherwise wait for the player to select another unit.
		}

		// ------------------------------------------------------------------ //
		//  Public Queries
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Returns all units on the active team that can still be selected
		/// for activation this round.
		/// </summary>
		public List<Unit> GetActivatableUnits(int teamIndex)
		{
			AssertValidTeam(teamIndex);
			return _rosters[teamIndex]
				.Where(u => u.Stats.IsActive && !_activatedUnits[teamIndex].Contains(u))
				.ToList();
		}

		/// <summary>
		/// Returns true if the given unit can currently be selected for
		/// activation by the active player.
		/// </summary>
		public bool CanActivate(Unit unit) =>
			IsMatchRunning &&
			unit.TeamIndex == ActiveTeamIndex &&
			unit.Stats.IsActive &&
			!_activatedUnits[ActiveTeamIndex].Contains(unit) &&
			ActiveUnit == null;

		/// <summary>
		/// Returns true if the given team has at least one unit that
		/// has not yet activated and is not KO'd or dead.
		/// </summary>
		public bool HasEligibleUnits(int teamIndex)
		{
			AssertValidTeam(teamIndex);
			return _rosters[teamIndex]
				.Any(u => u.Stats.IsActive && !_activatedUnits[teamIndex].Contains(u));
		}

		/// <summary>Returns the full roster for a team.</summary>
		public IReadOnlyList<Unit> GetRoster(int teamIndex)
		{
			AssertValidTeam(teamIndex);
			return _rosters[teamIndex].AsReadOnly();
		}

		/// <summary>Returns all living units across all three teams.</summary>
		public IEnumerable<Unit> GetAllActiveUnits() =>
			_rosters.SelectMany(roster => roster.Where(u => u.Stats.IsActive));

		// ------------------------------------------------------------------ //
		//  Private Helpers
		// ------------------------------------------------------------------ //

		private static void AssertValidTeam(int teamIndex)
		{
			if (teamIndex < 0 || teamIndex >= TeamCount)
				throw new System.ArgumentOutOfRangeException(
					nameof(teamIndex),
					$"Team index must be 0–{TeamCount - 1}, got {teamIndex}.");
		}
	}
}
