using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using CrushDeluxe.Units;
using CrushDeluxe.Arena;

namespace CrushDeluxe.Core
{
	/// <summary>
	/// Top-level match coordinator. Owns the three teams, wires subsystem
	/// events together, tracks score, and manages the match lifecycle from
	/// setup through to post-match cleanup.
	///
	/// Responsibility boundaries:
	///   GameManager  — match state, score, win conditions, subsystem wiring
	///   TurnManager  — turn/activation sequencing
	///   BallManager  — ball state, dispensers, pickup/throw/catch/scoring
	///   CombatResolver — check and injury resolution (stateless)
	///   ArenaGrid    — tile occupancy, pathfinding, threat zones
	///   LeagueManager — post-match XP, injuries, roster persistence (future)
	///
	/// Attach to a persistent node in Arena.tscn, or register as an Autoload.
	/// Wire subsystem references in the Inspector or via Initialise().
	/// </summary>
	public partial class GameManager : Node
	{
		// ------------------------------------------------------------------ //
		//  Exports
		// ------------------------------------------------------------------ //

		[Export] public TurnManager TurnManager { get; set; }
		[Export] public BallManager BallManager { get; set; }
		[Export] public ArenaGrid ArenaGrid { get; set; }

		/// <summary>
		/// XP award rules for this match. Assign a .tres asset in the Inspector.
		/// If null, no XP is awarded but the event log is still recorded.
		/// </summary>
		[Export] public XPAwardTable AwardTable { get; set; }

		// ------------------------------------------------------------------ //
		//  Tuning
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Maximum number of rounds before the match ends as a draw.
		/// Set to 0 to disable the round limit (match only ends on a score).
		/// </summary>
		[Export] public int RoundLimit { get; set; } = 16;

		// ------------------------------------------------------------------ //
		//  Events
		// ------------------------------------------------------------------ //

		/// <summary>Match setup is complete and the first turn is about to begin.</summary>
		public event Action MatchStarted;

		/// <summary>Match has ended. Carries the full match record including XP.</summary>
		public event Action<MatchRecord> MatchEnded;

		/// <summary>A team's score changed.</summary>
		public event Action<int, int> ScoreChanged; // (teamIndex, newScore)

		/// <summary>The round limit was reached with no score — match is a draw.</summary>
		public event Action<int> RoundLimitReached; // (roundNumber)

		// ------------------------------------------------------------------ //
		//  State
		// ------------------------------------------------------------------ //

		/// <summary>Current match state.</summary>
		public MatchState State { get; private set; } = MatchState.Idle;

		/// <summary>Scores per team index. Indexed 0–2.</summary>
		public int[] Scores { get; } = new int[TurnManager.TeamCount];

		/// <summary>Running match record — event log accumulated during the match.</summary>
		private MatchRecord _record;

		/// <summary>Team data (name, roster) for each of the three teams.</summary>
		private readonly TeamData[] _teams = new TeamData[TurnManager.TeamCount];

		// ------------------------------------------------------------------ //
		//  Setup
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Registers a team before the match starts.
		/// Call once per team (indices 0, 1, 2) before StartMatch().
		/// </summary>
		public void RegisterTeam(int teamIndex, string teamName, List<Unit> roster)
		{
			AssertValidTeam(teamIndex);
			_teams[teamIndex] = new TeamData(teamName, roster);
		}

		/// <summary>
		/// Wires all subsystem events and starts the match.
		/// All three teams must be registered before calling this.
		/// </summary>
		public void StartMatch(List<Vector2I> dispenserCells)
		{
			for (int i = 0; i < TurnManager.TeamCount; i++)
			{
				if (_teams[i] == null)
					throw new InvalidOperationException(
						$"GameManager.StartMatch: team {i} has not been registered.");
			}

			// Reset scores.
			for (int i = 0; i < Scores.Length; i++)
				Scores[i] = 0;

			// Create a fresh match record.
			_record = new MatchRecord { AwardTable = AwardTable };

			// Wire subsystem events.
			WireEvents();

			// Hand rosters to TurnManager.
			for (int i = 0; i < TurnManager.TeamCount; i++)
				TurnManager.RegisterTeam(i, _teams[i].Roster);

			// Initialise BallManager.
			BallManager.Initialise(dispenserCells, ArenaGrid);

			State = MatchState.InProgress;
			MatchStarted?.Invoke();

			TurnManager.StartMatch();
		}

		/// <summary>
		/// Immediately ends the match with the given result.
		/// Called internally on score or round limit, but can also be called
		/// externally to force-end a match (e.g. a team forfeits).
		/// </summary>
		public void EndMatch(MatchResult result)
		{
			if (State != MatchState.InProgress)
				return;

			State = MatchState.Finished;
			TurnManager.EndMatch();
			UnwireEvents();

			// Finalise the match record — derive stats, awards, and XP.
			_record.Calculate(result.WinnerIndex);
			GD.Print(_record.Summary());

			MatchEnded?.Invoke(_record);
		}

		// ------------------------------------------------------------------ //
		//  Public Queries
		// ------------------------------------------------------------------ //

		/// <summary>Returns the name of the team at the given index.</summary>
		public string GetTeamName(int teamIndex)
		{
			AssertValidTeam(teamIndex);
			return _teams[teamIndex]?.Name ?? $"Team {teamIndex}";
		}

		/// <summary>Returns the roster for a team.</summary>
		public IReadOnlyList<Unit> GetRoster(int teamIndex)
		{
			AssertValidTeam(teamIndex);
			return _teams[teamIndex]?.Roster.AsReadOnly()
				?? new List<Unit>().AsReadOnly();
		}

		/// <summary>
		/// Returns the index of the team currently leading, or -1 if tied.
		/// </summary>
		public int LeadingTeam()
		{
			int max = Scores.Max();
			int count = Scores.Count(s => s == max);
			return count == 1 ? Array.IndexOf(Scores, max) : -1;
		}

		// ------------------------------------------------------------------ //
		//  Private Helpers
		// ------------------------------------------------------------------ //

		// Temporary state for correlating BallThrown → BallCaught/BallScattered
		private Unit _pendingThrower = null;
		private int _pendingThrowDistance = 0;

		private void OnBallScored(Unit scorer, int teamIndex)
		{
			_record.RecordEvent(MatchEvent.TouchdownScored(TurnManager.CurrentRound, scorer));

			Scores[teamIndex]++;
			ScoreChanged?.Invoke(teamIndex, Scores[teamIndex]);

			GD.Print($"{_teams[teamIndex].Name} scores! " +
					 $"({string.Join(" - ", Scores.Select((s, i) => $"{_teams[i].Name} {s}"))})");

			EndMatch(BuildResult(winnerIndex: teamIndex, reason: MatchEndReason.Scored));
		}

		private void OnRoundEnded(int roundNumber)
		{
			if (RoundLimit > 0 && roundNumber >= RoundLimit)
			{
				RoundLimitReached?.Invoke(roundNumber);
				EndMatch(BuildResult(winnerIndex: HighestScoringTeam(), reason: MatchEndReason.RoundLimit));
			}
		}

		private void OnBallPickedUp(Unit carrier) =>
			_record.RecordEvent(MatchEvent.BallPickedUp(
				TurnManager.CurrentRound, carrier, carrier.GridPosition));

		private void OnBallDropped(Vector2I cell) =>
			_record.RecordEvent(MatchEvent.BallDropped(
				TurnManager.CurrentRound, BallManager.Carrier, cell));

		private void OnBallThrown(Unit thrower, Vector2I targetCell)
		{
			// Store throw context — resolved to PassCompleted or PassAttempted
			// when BallCaught or BallScattered fires next.
			_pendingThrower = thrower;
			_pendingThrowDistance = Mathf.Abs(thrower.GridPosition.X - targetCell.X)
								  + Mathf.Abs(thrower.GridPosition.Y - targetCell.Y);
		}

		private void OnBallCaught(Unit catcher)
		{
			if (_pendingThrower != null)
			{
				_record.RecordEvent(MatchEvent.PassCompleted(
					TurnManager.CurrentRound, _pendingThrower, catcher,
					default, _pendingThrowDistance));
				_record.RecordEvent(MatchEvent.BallCaught(
					TurnManager.CurrentRound, catcher));
				_pendingThrower = null;
			}
		}

		private void OnBallScattered(Vector2I cell)
		{
			if (_pendingThrower != null)
			{
				_record.RecordEvent(MatchEvent.PassAttempted(
					TurnManager.CurrentRound, _pendingThrower,
					default, _pendingThrowDistance));
				_pendingThrower = null;
			}
		}

		private void OnUnitElectrocuted(Unit unit, InjuryResult injury) =>
			_record.RecordEvent(MatchEvent.ElectrocutionSurvived(
				TurnManager.CurrentRound, unit, injury));

		private void OnUnitActivationEnded(Unit unit) =>
			_record.RecordEvent(MatchEvent.ActivationCompleted(
				TurnManager.CurrentRound, unit));

		private void WireEvents()
		{
			BallManager.BallScored += OnBallScored;
			BallManager.BallPickedUp += OnBallPickedUp;
			BallManager.BallDropped += OnBallDropped;
			BallManager.BallThrown += OnBallThrown;
			BallManager.BallCaught += OnBallCaught;
			BallManager.BallScattered += OnBallScattered;
			BallManager.UnitElectrocuted += OnUnitElectrocuted;
			TurnManager.RoundEnded += OnRoundEnded;
			TurnManager.UnitActivationEnded += OnUnitActivationEnded;
		}

		private void UnwireEvents()
		{
			BallManager.BallScored -= OnBallScored;
			BallManager.BallPickedUp -= OnBallPickedUp;
			BallManager.BallDropped -= OnBallDropped;
			BallManager.BallThrown -= OnBallThrown;
			BallManager.BallCaught -= OnBallCaught;
			BallManager.BallScattered -= OnBallScattered;
			BallManager.UnitElectrocuted -= OnUnitElectrocuted;
			TurnManager.RoundEnded -= OnRoundEnded;
			TurnManager.UnitActivationEnded -= OnUnitActivationEnded;
		}

		/// <summary>
		/// Returns the index of the highest-scoring team, or -1 if tied.
		/// Used when the round limit ends the match.
		/// </summary>
		private int HighestScoringTeam()
		{
			int max = Scores.Max();
			int count = Scores.Count(s => s == max);
			return count == 1 ? Array.IndexOf(Scores, max) : -1;
		}

		private MatchResult BuildResult(int winnerIndex, MatchEndReason reason)
		{
			return new MatchResult
			{
				WinnerIndex = winnerIndex,
				Reason = reason,
				FinalScores = (int[])Scores.Clone(),
				TeamNames = _teams.Select(t => t?.Name ?? "Unknown").ToArray(),
			};
		}

		private static void AssertValidTeam(int teamIndex)
		{
			if (teamIndex < 0 || teamIndex >= TurnManager.TeamCount)
				throw new ArgumentOutOfRangeException(
					nameof(teamIndex),
					$"Team index must be 0–{TurnManager.TeamCount - 1}, got {teamIndex}.");
		}

		// ------------------------------------------------------------------ //
		//  Godot Lifecycle
		// ------------------------------------------------------------------ //

		public override void _ExitTree()
		{
			// Safety net — unwire events if the node is removed mid-match.
			if (State == MatchState.InProgress)
				UnwireEvents();
		}

		// ------------------------------------------------------------------ //
		//  Inner Types
		// ------------------------------------------------------------------ //

		private class TeamData
		{
			public string Name { get; }
			public List<Unit> Roster { get; }

			public TeamData(string name, List<Unit> roster)
			{
				Name = name;
				Roster = roster;
			}
		}
	}

	// ------------------------------------------------------------------ //
	//  Supporting Types
	// ------------------------------------------------------------------ //

	public enum MatchState
	{
		/// <summary>No match is running.</summary>
		Idle,

		/// <summary>Match is currently in progress.</summary>
		InProgress,

		/// <summary>Match has ended.</summary>
		Finished,
	}

	public enum MatchEndReason
	{
		/// <summary>A team scored by carrying the ball to the goal.</summary>
		Scored,

		/// <summary>Round limit reached — winner is the highest scorer, or draw.</summary>
		RoundLimit,

		/// <summary>A team forfeited or was eliminated.</summary>
		Forfeit,
	}

	/// <summary>
	/// Describes the outcome of a completed match.
	/// Passed to the MatchEnded event and eventually to LeagueManager.
	/// </summary>
	public class MatchResult
	{
		/// <summary>Index of the winning team, or -1 for a draw.</summary>
		public int WinnerIndex { get; set; }

		/// <summary>Why the match ended.</summary>
		public MatchEndReason Reason { get; set; }

		/// <summary>Final scores for each team at match end.</summary>
		public int[] FinalScores { get; set; }

		/// <summary>Team names in index order.</summary>
		public string[] TeamNames { get; set; }

		public bool IsDraw => WinnerIndex == -1;

		public override string ToString()
		{
			var parts = new string[FinalScores.Length];
			for (int i = 0; i < FinalScores.Length; i++)
				parts[i] = $"{TeamNames[i]}: {FinalScores[i]}";
			string scores = string.Join(", ", parts);

			return IsDraw
				? $"Draw ({Reason}) [{scores}]"
				: $"{TeamNames[WinnerIndex]} wins ({Reason}) [{scores}]";
		}
	}
}
