using Godot;
using System;
using System.Collections.Generic;
using CrushDeluxe.Units;
using CrushDeluxe.Arena;

namespace CrushDeluxe.Core
{
	/// <summary>
	/// Manages the B.A.L.L. throughout a match: dispenser setup, pickup attempts,
	/// carry, throw/catch resolution, electrocution, and scoring.
	///
	/// Ball states:
	///   Hidden    — ball is inside one of the arena dispensers, not yet found.
	///   Loose     — ball is on the ground at a known grid cell (dropped or fumbled).
	///   Carried   — ball is held by a unit.
	///   Scored    — ball has been carried into the revealed goal cell. Match over.
	///
	/// Attach to a persistent node in Arena.tscn, or register as an Autoload.
	/// Wire up ArenaGrid in the Inspector or via Initialise().
	/// </summary>
	public partial class BallManager : Node
	{
		// ------------------------------------------------------------------ //
		//  Exports
		// ------------------------------------------------------------------ //

		[Export] public ArenaGrid Grid { get; set; }

		// ------------------------------------------------------------------ //
		//  Tuning Constants
		// ------------------------------------------------------------------ //

		/// <summary>
		/// HD + 1d100 must meet or exceed this for a ground pickup to succeed.
		/// </summary>
		public const int PickupThreshold = 50;

		/// <summary>
		/// HD + 1d100 must meet or exceed this for a catch to succeed.
		/// </summary>
		public const int CatchThreshold = 50;

		/// <summary>
		/// Throw accuracy threshold. HD + 1d100 vs this; if failed, the ball
		/// scatters from the intended target cell.
		/// </summary>
		public const int ThrowThreshold = 50;

		/// <summary>
		/// Maximum throw range in tiles. Throws beyond this always fail.
		/// May later be modified by the thrower's HD stat.
		/// </summary>
		public const int MaxThrowRange = 6;

		// ------------------------------------------------------------------ //
		//  State
		// ------------------------------------------------------------------ //

		/// <summary>Current state of the ball.</summary>
		public BallState State { get; private set; } = BallState.Hidden;

		/// <summary>
		/// The unit currently carrying the ball, or null if not carried.
		/// </summary>
		public Unit Carrier { get; private set; } = null;

		/// <summary>
		/// Grid cell where the ball is resting (Loose state only).
		/// Undefined in Hidden, Carried, and Scored states.
		/// </summary>
		public Vector2I LooseCell { get; private set; }

		/// <summary>All dispenser cells on the arena.</summary>
		private readonly List<Vector2I> _allDispensers = new();

		/// <summary>
		/// Dispensers that have already been opened this match.
		/// Used for lazy ball evaluation — the ball has not been pre-assigned
		/// to any specific dispenser.
		/// </summary>
		private readonly HashSet<Vector2I> _openedDispensers = new();

		/// <summary>Whether the goal has been revealed (ball picked up at least once).</summary>
		private bool _goalRevealed = false;

		// ------------------------------------------------------------------ //
		//  Events
		// ------------------------------------------------------------------ //

		/// <summary>Ball was successfully picked up from a dispenser or the ground.</summary>
		public event Action<Unit> BallPickedUp;

		/// <summary>Ball was dropped (carrier knocked down or KO'd).</summary>
		public event Action<Vector2I> BallDropped;

		/// <summary>Ball was thrown.</summary>
		public event Action<Unit, Vector2I> BallThrown;

		/// <summary>Ball was caught by a unit.</summary>
		public event Action<Unit> BallCaught;

		/// <summary>Ball scatter landed on a cell (failed throw or catch).</summary>
		public event Action<Vector2I> BallScattered;

		/// <summary>A unit opened a trap dispenser and was electrocuted.</summary>
		public event Action<Unit, InjuryResult> UnitElectrocuted;

		/// <summary>Ball was carried into the goal. Match is over.</summary>
		public event Action<Unit, int> BallScored;

		// ------------------------------------------------------------------ //
		//  Initialisation
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Sets up dispensers for the match. Call after the arena is loaded.
		/// The ball location is NOT assigned here — it is determined lazily
		/// when units open dispensers (see OpenDispenser).
		/// </summary>
		public void Initialise(List<Vector2I> dispenserCells, ArenaGrid grid)
		{
			Grid = grid;
			_allDispensers.Clear();
			_allDispensers.AddRange(dispenserCells);
			_openedDispensers.Clear();

			State = BallState.Hidden;
			Carrier = null;

			GD.Print($"BallManager: {dispenserCells.Count} dispenser(s) registered. " +
					 $"Ball location undetermined until first touch.");
		}

		// ------------------------------------------------------------------ //
		//  Dispenser Interaction
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Called when a unit attempts to open a dispenser.
		///
		/// Ball location is evaluated lazily:
		///   - If only one dispenser remains unopened, it must contain the ball.
		///   - Otherwise, the ball is here with probability 1/remainingCount,
		///     giving each remaining dispenser an equal chance.
		///   - A lucky/unlucky trait on the unit can bias this probability
		///     via the luckModifier parameter (positive = luckier, negative = unluckier).
		///     The modifier shifts the effective probability by that fraction,
		///     clamped to [0, 1].
		///
		/// If the ball is found, a pickup attempt is made (HD roll).
		/// If the ball is not found, the unit is electrocuted (injury roll).
		///
		/// Returns a DispenserResult describing what happened.
		/// </summary>
		public DispenserResult OpenDispenser(Unit unit, Vector2I dispenserCell,
											 float luckModifier = 0f)
		{
			if (!_allDispensers.Contains(dispenserCell))
			{
				GD.PrintErr($"BallManager.OpenDispenser: {dispenserCell} is not a registered dispenser.");
				return new DispenserResult { WasCorrectDispenser = false, WasTrap = false };
			}

			if (State != BallState.Hidden)
			{
				GD.PrintErr("BallManager.OpenDispenser: ball is no longer hidden.");
				return new DispenserResult { WasCorrectDispenser = false, WasTrap = false };
			}

			if (_openedDispensers.Contains(dispenserCell))
			{
				GD.PrintErr($"BallManager.OpenDispenser: {dispenserCell} has already been opened.");
				return new DispenserResult { WasCorrectDispenser = false, WasTrap = false };
			}

			// --- Lazy ball evaluation ---
			int remaining = _allDispensers.Count - _openedDispensers.Count;
			bool hasBall;

			if (remaining == 1)
			{
				// Last dispenser — must contain the ball.
				hasBall = true;
			}
			else
			{
				// Base probability: 1 / remaining dispensers.
				float baseProbability = 1f / remaining;
				float finalProbability = Mathf.Clamp(baseProbability + luckModifier, 0f, 1f);
				hasBall = GD.Randf() < finalProbability;
			}

			_openedDispensers.Add(dispenserCell);

			if (hasBall)
			{
				PickupResult pickup = AttemptPickup(unit, dispenserCell, fromDispenser: true);
				return new DispenserResult
				{
					WasCorrectDispenser = true,
					WasTrap = false,
					Pickup = pickup,
				};
			}
			else
			{
				InjuryResult injury = ElectrocuteUnit(unit);
				UnitElectrocuted?.Invoke(unit, injury);
				return new DispenserResult
				{
					WasCorrectDispenser = false,
					WasTrap = true,
					ElectrocutionInjury = injury,
				};
			}
		}

		// ------------------------------------------------------------------ //
		//  Pickup
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Attempts a ball pickup from the ground (Loose state).
		/// The unit must be on or adjacent to LooseCell.
		/// Costs 1 AP. Returns a PickupResult.
		/// </summary>
		public PickupResult AttemptGroundPickup(Unit unit)
		{
			if (State != BallState.Loose)
			{
				GD.PrintErr("BallManager.AttemptGroundPickup: ball is not loose.");
				return new PickupResult { Success = false };
			}

			return AttemptPickup(unit, LooseCell, fromDispenser: false);
		}

		/// <summary>
		/// Internal pickup resolution. Rolls HD + 1d100 vs PickupThreshold.
		/// On success, the unit becomes the carrier and the goal is revealed
		/// if this is the first pickup of the match.
		/// </summary>
		private PickupResult AttemptPickup(Unit unit, Vector2I ballCell, bool fromDispenser)
		{
			int roll = GD.RandRange(1, 100);
			int score = unit.Stats.HD + roll;
			bool success = score >= PickupThreshold;

			if (success)
			{
				SetCarrier(unit);

				// Reveal the goal on first pickup.
				if (!_goalRevealed)
				{
					_goalRevealed = true;
					Grid.RevealGoal();
				}

				BallPickedUp?.Invoke(unit);
			}
			else
			{
				// Failed pickup — ball scatters one tile from ballCell.
				if (State == BallState.Loose || fromDispenser)
				{
					Vector2I scatterCell = ScatterFrom(ballCell, range: 1);
					SetLoose(scatterCell);
					BallScattered?.Invoke(scatterCell);
				}
			}

			return new PickupResult
			{
				Success = success,
				Roll = roll,
				HDStat = unit.Stats.HD,
				Score = score,
				BallCell = ballCell,
			};
		}

		// ------------------------------------------------------------------ //
		//  Drop
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Drops the ball at the carrier's current grid position.
		/// Called automatically by Unit.DropBall(), which is triggered by
		/// CombatResolver.ApplyKnockdown().
		///
		/// The ball stays on the cell — no scatter on a simple drop.
		/// </summary>
		public void OnCarrierDroppedBall(Unit unit)
		{
			if (Carrier != unit)
				return;

			Vector2I dropCell = unit.GridPosition;
			SetLoose(dropCell);
			BallDropped?.Invoke(dropCell);
		}

		// ------------------------------------------------------------------ //
		//  Throw / Catch
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Resolves a throw from the carrier to a target cell.
		///
		/// Throw resolution:
		///   1. Range check — if distance > MaxThrowRange, throw always fails.
		///   2. Accuracy roll: HD + 1d100 vs ThrowThreshold.
		///      On success: ball lands on targetCell.
		///      On failure: ball scatters from targetCell (1–3 tiles depending
		///      on how badly the roll failed).
		///   3. If a unit occupies the landing cell, they attempt a catch (HD roll).
		///      Otherwise the ball is Loose on the landing cell.
		///
		/// Returns a ThrowResult describing the full sequence.
		/// Costs 1 AP on the thrower.
		/// </summary>
		public ThrowResult ResolveThrow(Unit thrower, Vector2I targetCell)
		{
			if (State != BallState.Carried || Carrier != thrower)
			{
				GD.PrintErr("BallManager.ResolveThrow: unit is not the carrier.");
				return new ThrowResult { ThrowSuccess = false };
			}

			// Range check.
			int distance = ManhattanDistance(thrower.GridPosition, targetCell);
			if (distance > MaxThrowRange)
			{
				// Too far — ball drops at thrower's feet.
				thrower.DropBall();
				OnCarrierDroppedBall(thrower);
				return new ThrowResult
				{
					ThrowSuccess = false,
					OutOfRange = true,
					LandCell = thrower.GridPosition,
				};
			}

			// Accuracy roll.
			int throwRoll = GD.RandRange(1, 100);
			int throwScore = thrower.Stats.HD + throwRoll;
			bool throwHit = throwScore >= ThrowThreshold;

			// Determine landing cell.
			Vector2I landCell = throwHit
				? targetCell
				: ScatterFrom(targetCell, ScatterRange(throwScore));

			// Release ball from thrower.
			thrower.DropBall();
			BallThrown?.Invoke(thrower, targetCell);

			// Check for a catcher on the landing cell.
			Unit occupant = Grid.GetOccupant(landCell);
			CatchResult catchResult = default;

			if (occupant != null && occupant.Stats.IsActive)
			{
				catchResult = ResolveCatch(occupant, landCell);
			}
			else
			{
				SetLoose(landCell);
				if (!throwHit)
					BallScattered?.Invoke(landCell);
			}

			return new ThrowResult
			{
				ThrowSuccess = throwHit,
				OutOfRange = false,
				ThrowRoll = throwRoll,
				HDStat = thrower.Stats.HD,
				ThrowScore = throwScore,
				TargetCell = targetCell,
				LandCell = landCell,
				Catch = catchResult,
			};
		}

		/// <summary>
		/// Resolves a catch attempt by a unit on a given cell.
		/// HD + 1d100 vs CatchThreshold. On failure the ball scatters.
		/// </summary>
		private CatchResult ResolveCatch(Unit unit, Vector2I ballCell)
		{
			int roll = GD.RandRange(1, 100);
			int score = unit.Stats.HD + roll;
			bool success = score >= CatchThreshold;

			if (success)
			{
				SetCarrier(unit);
				BallCaught?.Invoke(unit);
			}
			else
			{
				Vector2I scatterCell = ScatterFrom(ballCell, range: 1);
				SetLoose(scatterCell);
				BallScattered?.Invoke(scatterCell);
			}

			return new CatchResult
			{
				Success = success,
				Roll = roll,
				HDStat = unit.Stats.HD,
				Score = score,
				Catcher = unit,
			};
		}

		// ------------------------------------------------------------------ //
		//  Scoring
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Called by the movement system after a carrier moves.
		/// Checks if the carrier has entered the revealed goal cell and,
		/// if so, triggers a score.
		/// </summary>
		public void CheckForScore(Unit carrier)
		{
			if (State != BallState.Carried || Carrier != carrier)
				return;

			if (Grid.IsGoalCell(carrier.GridPosition))
			{
				State = BallState.Scored;
				BallScored?.Invoke(carrier, carrier.TeamIndex);
				GD.Print($"SCORE! {carrier.Stats.PlayerName} (team {carrier.TeamIndex}) scores!");
			}
		}

		// ------------------------------------------------------------------ //
		//  Public Queries
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Returns true if the given unit can attempt to open a dispenser.
		/// </summary>
		public bool CanOpenDispenser(Unit unit, Vector2I dispenserCell) =>
			State == BallState.Hidden &&
			_allDispensers.Contains(dispenserCell) &&
			!_openedDispensers.Contains(dispenserCell) &&
			IsAdjacentOrOn(unit.GridPosition, dispenserCell);

		/// <summary>
		/// Returns true if the given unit can attempt to pick up the loose ball.
		/// </summary>
		public bool CanPickUpBall(Unit unit) =>
			State == BallState.Loose &&
			IsAdjacentOrOn(unit.GridPosition, LooseCell) &&
			unit.Stats.IsActive;

		/// <summary>
		/// Returns true if the given unit can attempt a throw.
		/// </summary>
		public bool CanThrow(Unit unit, Vector2I targetCell) =>
			State == BallState.Carried &&
			Carrier == unit &&
			ManhattanDistance(unit.GridPosition, targetCell) <= MaxThrowRange;

		// ------------------------------------------------------------------ //
		//  Private Helpers
		// ------------------------------------------------------------------ //

		private void SetCarrier(Unit unit)
		{
			State = BallState.Carried;
			Carrier = unit;
			unit.PickUpBall();
		}

		private void SetLoose(Vector2I cell)
		{
			if (Carrier != null)
			{
				Carrier = null;
			}
			State = BallState.Loose;
			LooseCell = cell;
		}

		/// <summary>
		/// Electrocutes a unit: applies a free injury roll as if knocked down,
		/// using the unit's own ST as the "knocker" (the trap has no ST stat).
		/// The unit is knocked down but the electrocution is the injury source.
		/// </summary>
		private InjuryResult ElectrocuteUnit(Unit unit)
		{
			// Electrocution uses a fixed ST of 5 — painful but not always lethal.
			int knockerRoll = GD.RandRange(1, 100);
			int victimRoll = GD.RandRange(1, 100);
			const int electrocutionST = 5;
			int score = (electrocutionST + knockerRoll) - (unit.Stats.TG + victimRoll);

			var injury = new InjuryResult
			{
				KnockerRoll = knockerRoll,
				VictimRoll = victimRoll,
				KnockerST = electrocutionST,
				VictimTG = unit.Stats.TG,
				Score = score,
				Severity = ScoreToInjurySeverity(score),
			};

			// Apply the injury directly.
			switch (injury.Severity)
			{
				case InjurySeverity.Dead:
					unit.KnockOut();
					Grid.RemoveUnit(unit);
					unit.Die();
					break;
				case InjurySeverity.KnockedOut:
					unit.KnockOut();
					Grid.RemoveUnit(unit);
					break;
				case InjurySeverity.Stunned:
					unit.KnockDown(); // Electrocution knocks down first...
					unit.Stun();      // ...then stuns.
					break;
				default:
					unit.KnockDown();
					break;
			}

			return injury;
		}

		/// <summary>
		/// Returns a random cell within `range` tiles of `origin`,
		/// preferring empty cells. Falls back to origin if nothing is free.
		/// </summary>
		private Vector2I ScatterFrom(Vector2I origin, int range)
		{
			// Pick a random cardinal or diagonal direction and step 1..range tiles.
			Vector2I[] directions = {
				Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right,
				new Vector2I( 1,  1), new Vector2I(-1,  1),
				new Vector2I( 1, -1), new Vector2I(-1, -1),
			};

			Vector2I dir = directions[GD.RandRange(0, directions.Length - 1)];
			int distance = GD.RandRange(1, range);
			Vector2I target = origin + dir * distance;

			// If the cell is occupied or out of bounds, just stay at origin.
			if (Grid.IsCellPassable(target))
				return target;

			return origin;
		}

		/// <summary>
		/// Returns the scatter range based on how badly a throw roll failed.
		/// </summary>
		private static int ScatterRange(int throwScore)
		{
			int miss = ThrowThreshold - throwScore;
			if (miss >= 40) return 3;
			if (miss >= 20) return 2;
			return 1;
		}

		private static int ManhattanDistance(Vector2I a, Vector2I b) =>
			Mathf.Abs(a.X - b.X) + Mathf.Abs(a.Y - b.Y);

		private static bool IsAdjacentOrOn(Vector2I unit, Vector2I target) =>
			Mathf.Abs(unit.X - target.X) <= 1 && Mathf.Abs(unit.Y - target.Y) <= 1;

		private static InjurySeverity ScoreToInjurySeverity(int score)
		{
			if (score >= 41) return InjurySeverity.Dead;
			if (score >= 21) return InjurySeverity.KnockedOut;
			if (score >= 6) return InjurySeverity.Stunned;
			return InjurySeverity.None;
		}
	}

	// ------------------------------------------------------------------ //
	//  Ball State Enum
	// ------------------------------------------------------------------ //

	public enum BallState
	{
		/// <summary>Ball is inside a dispenser, location unknown to players.</summary>
		Hidden,

		/// <summary>Ball is on the ground at a known grid cell.</summary>
		Loose,

		/// <summary>Ball is being carried by a unit.</summary>
		Carried,

		/// <summary>Ball has been scored. Match is over.</summary>
		Scored,
	}

	// ------------------------------------------------------------------ //
	//  Result Types
	// ------------------------------------------------------------------ //

	/// <summary>Result of opening a dispenser.</summary>
	public readonly struct DispenserResult
	{
		public bool WasCorrectDispenser { get; init; }
		public bool WasTrap { get; init; }
		public PickupResult Pickup { get; init; }
		public InjuryResult ElectrocutionInjury { get; init; }
	}

	/// <summary>Result of a ball pickup attempt.</summary>
	public readonly struct PickupResult
	{
		public bool Success { get; init; }
		public int Roll { get; init; }
		public int HDStat { get; init; }
		public int Score { get; init; }
		public Vector2I BallCell { get; init; }

		public override string ToString() =>
			$"Pickup: HD{HDStat}+{Roll}={Score} vs {BallManager.PickupThreshold} → {(Success ? "SUCCESS" : "FAIL")}";
	}

	/// <summary>Result of a throw attempt.</summary>
	public readonly struct ThrowResult
	{
		public bool ThrowSuccess { get; init; }
		public bool OutOfRange { get; init; }
		public int ThrowRoll { get; init; }
		public int HDStat { get; init; }
		public int ThrowScore { get; init; }
		public Vector2I TargetCell { get; init; }
		public Vector2I LandCell { get; init; }
		public CatchResult Catch { get; init; }

		public override string ToString() =>
			OutOfRange
				? "Throw: OUT OF RANGE"
				: $"Throw: HD{HDStat}+{ThrowRoll}={ThrowScore} vs {BallManager.ThrowThreshold} → "
				+ (ThrowSuccess ? $"on target ({TargetCell})" : $"scatter to ({LandCell})")
				+ (Catch.Catcher != null ? $" | {Catch}" : " | no catcher");
	}

	/// <summary>Result of a catch attempt.</summary>
	public readonly struct CatchResult
	{
		public bool Success { get; init; }
		public int Roll { get; init; }
		public int HDStat { get; init; }
		public int Score { get; init; }
		public Unit Catcher { get; init; }

		public override string ToString() =>
			$"Catch: HD{HDStat}+{Roll}={Score} vs {BallManager.CatchThreshold} → {(Success ? "CAUGHT" : "DROPPED")}";
	}
}
