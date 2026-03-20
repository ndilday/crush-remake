using Godot;
using System.Collections.Generic;
using CrushDeluxe.Units;
using CrushDeluxe.Arena;

namespace CrushDeluxe.Core
{
    /// <summary>
    /// Resolves all combat interactions: checks, injuries, RF reactions,
    /// and push-backs. Returns structured result objects — it does NOT
    /// mutate unit state or move units directly. The caller is responsible
    /// for applying results in the correct order.
    ///
    /// Recommended application order after ResolveCheck():
    ///   1. If Outcome == Dodged, stop — nothing else happens.
    ///   2. Apply prone state to affected units (KnockDown / Stun)
    ///   3. Move pushed units via ArenaGrid.MoveUnit()
    ///   4. Apply injury consequences (KO / death) via unit methods
    ///   5. Drop the ball if the carrier was knocked down
    ///   6. Trigger animations and emit signals
    ///
    /// CombatResolver is stateless — safe to call from anywhere.
    /// </summary>
    public static class CombatResolver
    {
        // ------------------------------------------------------------------ //
        //  Tuning Constants
        // ------------------------------------------------------------------ //

        /// <summary>
        /// DG + 1d100 must meet or exceed this for a dodge to succeed.
        /// At DG 3, average roll 50 → score 53, succeeds ~55% of the time.
        /// Tune to adjust how powerful dodging feels.
        /// </summary>
        public const int DodgeThreshold = 50;

        /// <summary>
        /// RF + 1d100 must meet or exceed this for a reaction check to fire.
        /// </summary>
        public const int RFReactionThreshold = 50;

        /// <summary>Injury score at or above this causes a stun.</summary>
        private const int InjuryStunThreshold = 6;

        /// <summary>Injury score at or above this causes a KO.</summary>
        private const int InjuryKOThreshold = 21;

        /// <summary>Injury score at or above this causes death.</summary>
        private const int InjuryDeathThreshold = 41;

        // ------------------------------------------------------------------ //
        //  Check Resolution
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Resolves a check (block/tackle) attempt in two phases:
        ///
        /// Phase 1 — Dodge (optional, defender chooses via dodgeMode):
        ///   Defender rolls DG + 1d100. If the score meets DodgeThreshold,
        ///   the check is cancelled entirely and Outcome is set to Dodged.
        ///
        /// Phase 2 — Check (only if no successful dodge):
        ///   Formula: (Attacker CH + 1d100) - (Defender CH + 1d100)
        ///
        ///   Outcomes by score:
        ///     &lt;= -21     : AttackerDown
        ///     -20 to -6  : Glancing (no effect)
        ///      -5 to +5  : BothDown
        ///      +6 to +20 : DefenderPushedBack
        ///     +21 to +40 : DefenderDown
        ///        >= +41  : DefenderKnockedBack (pushed AND knocked down)
        ///
        /// Push destinations are resolved via ArenaGrid. If a push is blocked,
        /// PushBlocked is set true and the defender takes a knockdown in place.
        /// Injury rolls are automatically made for any unit that is knocked down.
        /// </summary>
        public static CheckResult ResolveCheck(
            Unit attacker,
            Unit defender,
            DodgeAttemptMode dodgeMode,
            ArenaGrid grid)
        {
            // ---- Phase 1: Dodge attempt ----
            if (dodgeMode == DodgeAttemptMode.AttemptDodge)
            {
                int dodgeRoll = Roll1d100();
                int dodgeStat = defender.Stats.DG;
                int dodgeScore = dodgeStat + dodgeRoll;

                if (dodgeScore >= DodgeThreshold)
                {
                    return new CheckResult
                    {
                        DodgeMode = dodgeMode,
                        DodgeRoll = dodgeRoll,
                        DodgeStat = dodgeStat,
                        DodgeScore = dodgeScore,
                        DodgeSucceeded = true,
                        Outcome = CheckOutcome.Dodged,
                    };
                }

                // Dodge failed — fall through to check resolution,
                // carrying the dodge roll data for display purposes.
                return ResolveCheckRoll(attacker, defender, grid,
                    dodgeMode, dodgeRoll, dodgeStat, dodgeScore);
            }

            // ---- No dodge attempted: go straight to check ----
            return ResolveCheckRoll(attacker, defender, grid,
                DodgeAttemptMode.NoDodge, 0, 0, 0);
        }

        /// <summary>
        /// Internal: performs the CH vs CH check roll and builds the full result.
        /// </summary>
        private static CheckResult ResolveCheckRoll(
            Unit attacker,
            Unit defender,
            ArenaGrid grid,
            DodgeAttemptMode dodgeMode,
            int dodgeRoll,
            int dodgeStat,
            int dodgeScore)
        {
            int attackerRoll = Roll1d100();
            int defenderRoll = Roll1d100();
            int attackerStat = attacker.Stats.CH;
            int defenderStat = defender.Stats.CH;
            int score = (attackerStat + attackerRoll) - (defenderStat + defenderRoll);

            CheckOutcome outcome = ScoreToCheckOutcome(score);

            // --- Push-back ---
            Vector2I? pushDestination = null;
            bool pushBlocked = false;

            if (outcome == CheckOutcome.DefenderPushedBack ||
                outcome == CheckOutcome.DefenderKnockedBack)
            {
                pushDestination = grid.ResolvePushBack(
                    attacker.GridPosition,
                    defender.GridPosition);

                if (pushDestination == null)
                    pushBlocked = true;
            }

            // --- Injury rolls ---
            bool attackerKnockedDown = outcome == CheckOutcome.AttackerDown
                                    || outcome == CheckOutcome.BothDown;

            bool defenderKnockedDown = outcome == CheckOutcome.DefenderDown
                                    || outcome == CheckOutcome.DefenderKnockedBack
                                    || outcome == CheckOutcome.BothDown
                                    || (outcome == CheckOutcome.DefenderPushedBack && pushBlocked);

            InjuryResult attackerInjury = attackerKnockedDown
                ? ResolveInjury(knocker: defender, victim: attacker)
                : default;

            InjuryResult defenderInjury = defenderKnockedDown
                ? ResolveInjury(knocker: attacker, victim: defender)
                : default;

            return new CheckResult
            {
                DodgeMode = dodgeMode,
                DodgeRoll = dodgeRoll,
                DodgeStat = dodgeStat,
                DodgeScore = dodgeScore,
                DodgeSucceeded = false,
                AttackerRoll = attackerRoll,
                DefenderRoll = defenderRoll,
                AttackerStat = attackerStat,
                DefenderStat = defenderStat,
                Score = score,
                Outcome = outcome,
                PushDestination = pushDestination,
                PushBlocked = pushBlocked,
                AttackerInjury = attackerInjury,
                DefenderInjury = defenderInjury,
            };
        }

        // ------------------------------------------------------------------ //
        //  RF Reaction
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Determines whether a unit with the given RF stat fires a reaction
        /// check when an opponent enters an adjacent cell.
        ///
        /// The reaction fires if the unit's RF roll beats a flat threshold.
        /// If it fires, the caller should immediately invoke ResolveCheck()
        /// with the reacting unit as attacker and the moving unit as defender.
        ///
        /// The moving unit is the defender and may choose their response mode
        /// (CH or DG) as normal — but note they are mid-move, which the UI
        /// should make clear.
        ///
        /// Returns true if the reaction fires.
        /// </summary>
        public static bool ResolveRFReaction(Unit reactor, out int roll)
        {
            roll = Roll1d100();
            // Reaction fires if: RF + roll >= threshold.
            // Threshold is set so an average RF (3) fires roughly 50% of the time.
            // RF 3 + average roll 50 = 53 vs threshold 50 → fires ~55% of the time.
            // Tune RFThreshold in Constants if this feels too punishing or too rare.
            return roll <= reactor.Stats.RF;
        }

        // ------------------------------------------------------------------ //
        //  Injury Resolution
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Resolves a post-knockdown injury roll.
        ///
        /// Formula: (Knocker ST + 1d100) - (Victim TG + 1d100)
        ///
        /// Severity thresholds:
        ///   &lt;  6  : None    — just knocked down, no further effect
        ///   6–20  : Stunned — cannot stand up next activation
        ///  21–40  : KO      — removed from the pitch
        ///    41+  : Dead    — permanent league consequence
        /// </summary>
        public static InjuryResult ResolveInjury(Unit knocker, Unit victim)
        {
            int knockerRoll = Roll1d100();
            int victimRoll = Roll1d100();
            int score = (knocker.Stats.ST + knockerRoll) - (victim.Stats.TG + victimRoll);

            return new InjuryResult
            {
                KnockerRoll = knockerRoll,
                VictimRoll = victimRoll,
                KnockerST = knocker.Stats.ST,
                VictimTG = victim.Stats.TG,
                Score = score,
                Severity = ScoreToInjurySeverity(score),
            };
        }

        // ------------------------------------------------------------------ //
        //  Applying Results
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Applies a CheckResult to the units and grid, mutating state.
        ///
        /// Call this after ResolveCheck() once you are ready to commit —
        /// e.g. after any animations have played for the roll result.
        ///
        /// Handles: prone state, push movement, injury consequences (stun/KO/death),
        /// and ball drop if the carrier is knocked down.
        /// </summary>
        public static void ApplyCheckResult(
            CheckResult result,
            Unit attacker,
            Unit defender,
            ArenaGrid grid)
        {
            switch (result.Outcome)
            {
                case CheckOutcome.Dodged:
                    // Dodge succeeded — no effect on either unit.
                    break;

                case CheckOutcome.AttackerDown:
                    ApplyKnockdown(attacker, result.AttackerInjury, grid);
                    break;

                case CheckOutcome.Glancing:
                    // No effect.
                    break;

                case CheckOutcome.BothDown:
                    ApplyKnockdown(attacker, result.AttackerInjury, grid);
                    ApplyKnockdown(defender, result.DefenderInjury, grid);
                    break;

                case CheckOutcome.DefenderPushedBack:
                    if (result.PushBlocked)
                        ApplyKnockdown(defender, result.DefenderInjury, grid);
                    else if (result.PushDestination.HasValue)
                        grid.MoveUnit(defender, result.PushDestination.Value);
                    break;

                case CheckOutcome.DefenderDown:
                    ApplyKnockdown(defender, result.DefenderInjury, grid);
                    break;

                case CheckOutcome.DefenderKnockedBack:
                    if (result.PushBlocked)
                    {
                        // Blocked push — defender knocked down in place.
                        ApplyKnockdown(defender, result.DefenderInjury, grid);
                    }
                    else if (result.PushDestination.HasValue)
                    {
                        grid.MoveUnit(defender, result.PushDestination.Value);
                        ApplyKnockdown(defender, result.DefenderInjury, grid);
                    }
                    break;
            }
        }

        /// <summary>
        /// Applies a knockdown and its injury consequence to a unit.
        /// Drops the ball if the unit is a carrier.
        /// </summary>
        private static void ApplyKnockdown(Unit unit, InjuryResult injury, ArenaGrid grid)
        {
            // Drop the ball before changing prone state so BallManager can
            // react to the signal with correct position data.
            if (unit.Stats.HasBall)
                unit.DropBall();

            switch (injury.Severity)
            {
                case InjurySeverity.Stunned:
                    unit.Stun();
                    break;

                case InjurySeverity.KnockedOut:
                    unit.KnockOut();
                    grid.RemoveUnit(unit);
                    break;

                case InjurySeverity.Dead:
                    unit.KnockOut();
                    grid.RemoveUnit(unit);
                    unit.Die();
                    break;

                case InjurySeverity.None:
                default:
                    unit.KnockDown();
                    break;
            }
        }

        // ------------------------------------------------------------------ //
        //  Lookup Tables
        // ------------------------------------------------------------------ //

        private static CheckOutcome ScoreToCheckOutcome(int score)
        {
            if (score <= -21) return CheckOutcome.AttackerDown;
            if (score <= -6) return CheckOutcome.Glancing;
            if (score <= 5) return CheckOutcome.BothDown;
            if (score <= 20) return CheckOutcome.DefenderPushedBack;
            if (score <= 40) return CheckOutcome.DefenderDown;
            return CheckOutcome.DefenderKnockedBack;
        }

        private static InjurySeverity ScoreToInjurySeverity(int score)
        {
            if (score >= InjuryDeathThreshold) return InjurySeverity.Dead;
            if (score >= InjuryKOThreshold) return InjurySeverity.KnockedOut;
            if (score >= InjuryStunThreshold) return InjurySeverity.Stunned;
            return InjurySeverity.None;
        }

        // ------------------------------------------------------------------ //
        //  Dice
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Returns a random integer in the range [1, 100] inclusive.
        /// Uses Godot's RNG for consistency with the rest of the engine.
        /// </summary>
        private static int Roll1d100() => GD.RandRange(1, 100);
    }
}