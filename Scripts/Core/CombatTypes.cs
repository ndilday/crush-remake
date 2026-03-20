using Godot;
using CrushDeluxe.Units;

namespace CrushDeluxe.Core
{
    // ------------------------------------------------------------------ //
    //  Enums
    // ------------------------------------------------------------------ //

    /// <summary>
    /// All possible outcomes of a check (block/tackle) attempt.
    /// Only reached if the defender's dodge attempt failed or was skipped.
    /// Determined by (Attacker CH + 1d100) - (Defender CH + 1d100).
    /// </summary>
    public enum CheckOutcome
    {
        /// <summary>Check never happened — defender's dodge attempt succeeded.</summary>
        Dodged,

        /// <summary>Score &lt;= -21. Attacker is knocked down.</summary>
        AttackerDown,

        /// <summary>Score -20 to -6. Glancing blow — no effect on either player.</summary>
        Glancing,

        /// <summary>Score -5 to +5. Both players knocked down.</summary>
        BothDown,

        /// <summary>Score +6 to +20. Defender pushed back one tile.</summary>
        DefenderPushedBack,

        /// <summary>Score +21 to +40. Defender knocked down.</summary>
        DefenderDown,

        /// <summary>Score >= +41. Defender knocked back one tile AND knocked down.</summary>
        DefenderKnockedBack,
    }

    /// <summary>
    /// Whether the defender chose to attempt a dodge before check resolution.
    /// Dodge is optional — the defender may choose to stand firm and go
    /// straight to the CH vs CH roll instead.
    /// </summary>
    public enum DodgeAttemptMode
    {
        /// <summary>Defender does not attempt to dodge. Proceed directly to check.</summary>
        NoDodge,

        /// <summary>
        /// Defender attempts to dodge. If successful the check is cancelled.
        /// If unsuccessful the check proceeds as normal.
        /// </summary>
        AttemptDodge,
    }

    /// <summary>
    /// Severity of an injury sustained after being knocked down.
    /// Determined by (Knocker ST + 1d100) - (Knocked-down TG + 1d100).
    /// </summary>
    public enum InjurySeverity
    {
        /// <summary>No lasting effect — the player is just knocked down.</summary>
        None,

        /// <summary>
        /// Player is Stunned — cannot stand up next activation,
        /// transitions to KnockedDown instead.
        /// </summary>
        Stunned,

        /// <summary>
        /// Player is badly hurt — KO'd and removed from the pitch.
        /// May miss future matches (determined by league injury table).
        /// </summary>
        KnockedOut,

        /// <summary>
        /// Player is killed — permanently removed from the league roster.
        /// </summary>
        Dead,
    }

    // ------------------------------------------------------------------ //
    //  Result Types
    // ------------------------------------------------------------------ //

    /// <summary>
    /// Full result of a check attempt, covering the optional dodge phase
    /// and (if the dodge failed or wasn't attempted) the check resolution.
    ///
    /// Returned by CombatResolver.ResolveCheck(). The caller should read
    /// this struct and apply consequences in order:
    ///   1. If Outcome == Dodged, nothing further happens.
    ///   2. Apply prone state to affected units (KnockDown / Stun)
    ///   3. Apply push-back move via ArenaGrid
    ///   4. Apply injury result (KO / death)
    ///   5. Trigger animations and signals
    /// </summary>
    public readonly struct CheckResult
    {
        // --- Dodge phase ---

        /// <summary>Whether the defender attempted a dodge.</summary>
        public DodgeAttemptMode DodgeMode { get; init; }

        /// <summary>
        /// The dodge roll (DG + 1d100). Populated if DodgeMode == AttemptDodge,
        /// zero otherwise.
        /// </summary>
        public int DodgeRoll { get; init; }

        /// <summary>Defender's DG stat at time of dodge. Zero if no dodge attempted.</summary>
        public int DodgeStat { get; init; }

        /// <summary>
        /// Total dodge score (DG + roll). Must meet or exceed DodgeThreshold
        /// to succeed. Zero if no dodge attempted.
        /// </summary>
        public int DodgeScore { get; init; }

        /// <summary>True if the dodge attempt succeeded and the check was cancelled.</summary>
        public bool DodgeSucceeded { get; init; }

        // --- Check phase (populated only if dodge failed or wasn't attempted) ---

        /// <summary>Raw 1d100 roll for the attacker. Zero if dodged.</summary>
        public int AttackerRoll { get; init; }

        /// <summary>Raw 1d100 roll for the defender. Zero if dodged.</summary>
        public int DefenderRoll { get; init; }

        /// <summary>Attacker's CH stat value used. Zero if dodged.</summary>
        public int AttackerStat { get; init; }

        /// <summary>Defender's CH stat value used. Zero if dodged.</summary>
        public int DefenderStat { get; init; }

        /// <summary>
        /// Final check score: (AttackerStat + AttackerRoll) - (DefenderStat + DefenderRoll).
        /// Zero if dodged.
        /// </summary>
        public int Score { get; init; }

        /// <summary>The outcome category. Dodged if the dodge succeeded.</summary>
        public CheckOutcome Outcome { get; init; }

        /// <summary>
        /// Destination cell for push-back moves (DefenderPushedBack or
        /// DefenderKnockedBack outcomes). Null if no push occurred or
        /// the push was blocked by a wall/unit.
        /// </summary>
        public Vector2I? PushDestination { get; init; }

        /// <summary>
        /// Whether a push was blocked by a wall or another unit, causing
        /// the defender to take a knockdown in place.
        /// </summary>
        public bool PushBlocked { get; init; }

        /// <summary>Injury result for the attacker (populated if AttackerDown or BothDown).</summary>
        public InjuryResult AttackerInjury { get; init; }

        /// <summary>Injury result for the defender (populated if defender was knocked down).</summary>
        public InjuryResult DefenderInjury { get; init; }

        public override string ToString()
        {
            if (DodgeSucceeded)
                return $"Dodge succeeded: DG {DodgeStat}+{DodgeRoll} = {DodgeScore} (threshold {CombatResolver.DodgeThreshold})";

            string s = $"Check: ({AttackerStat}+{AttackerRoll}) - ({DefenderStat}+{DefenderRoll}) = {Score} → {Outcome}";
            if (DodgeMode == DodgeAttemptMode.AttemptDodge)
                s = $"Dodge failed: {DodgeStat}+{DodgeRoll} = {DodgeScore} | " + s;
            if (PushBlocked)
                s += " [PUSH BLOCKED]";
            if (PushDestination.HasValue)
                s += $" → {PushDestination}";
            return s;
        }
    }

    /// <summary>
    /// Result of a post-knockdown injury roll.
    /// Determined by (Knocker ST + 1d100) - (Knocked-down TG + 1d100).
    /// </summary>
    public readonly struct InjuryResult
    {
        /// <summary>Raw 1d100 roll for the unit applying the injury (the knocker).</summary>
        public int KnockerRoll { get; init; }

        /// <summary>Raw 1d100 roll for the unit receiving the injury.</summary>
        public int VictimRoll { get; init; }

        /// <summary>Knocker's ST stat value used.</summary>
        public int KnockerST { get; init; }

        /// <summary>Victim's TG stat value used.</summary>
        public int VictimTG { get; init; }

        /// <summary>Final score: (KnockerST + KnockerRoll) - (VictimTG + VictimRoll).</summary>
        public int Score { get; init; }

        /// <summary>The severity outcome derived from Score.</summary>
        public InjurySeverity Severity { get; init; }

        /// <summary>True if this injury result has any effect beyond the knockdown itself.</summary>
        public bool HasEffect => Severity != InjurySeverity.None;

        public override string ToString() =>
            $"Injury: ({KnockerST}+{KnockerRoll}) - ({VictimTG}+{VictimRoll}) = {Score} → {Severity}";
    }
}