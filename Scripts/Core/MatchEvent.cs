using Godot;
using CrushDeluxe.Units;

namespace CrushDeluxe.Core
{
    // ------------------------------------------------------------------ //
    //  Event Type Enum
    // ------------------------------------------------------------------ //

    /// <summary>
    /// Every discrete recordable action during a match.
    /// Used as the key for XP award lookups in XPAwardTable.
    /// </summary>
    public enum MatchEventType
    {
        // --- Ball ---
        BallPickedUp,
        BallDropped,
        PassCompleted,      // Throw landed AND caught successfully
        PassAttempted,      // Throw attempted but not caught (scattered or dropped)
        BallCaught,         // Catch succeeded (receiving end of PassCompleted)
        TouchdownScored,

        // --- Combat ---
        CheckAttempted,     // Any check initiated
        CheckDodged,        // Defender successfully dodged a check
        CheckMissed,        // Attacker knocked down (result: AttackerDown)
        BothKnockedDown,    // Both down result
        DefenderPushedBack, // Push result
        DefenderKnockedDown,// Defender knocked down (Down or KnockedBack results)
        InjuryInflicted,    // Caused a Stun, KO, or death on another unit
        InjurySustained,    // Received a Stun, KO, or death
        DeathInflicted,     // Specifically caused a death (subset of InjuryInflicted)
        KOInflicted,        // Specifically caused a KO
        StunInflicted,      // Specifically caused a stun
        ElectrocutionSurvived, // Opened a trap dispenser and survived

        // --- Survival / misc ---
        ActivationCompleted,// Unit completed an activation (used for participation tracking)
        UnitKnockedOut,     // Unit was KO'd during the match
        UnitDied,           // Unit died during the match
    }

    // ------------------------------------------------------------------ //
    //  Match Event
    // ------------------------------------------------------------------ //

    /// <summary>
    /// A single recorded event during a match. Stored in MatchRecord.EventLog.
    ///
    /// Actors:
    ///   PrimaryUnit   — the unit who performed or initiated the action.
    ///   SecondaryUnit — the unit who received or was affected (nullable).
    ///
    /// All other context (rolls, cells, severity) is carried in the
    /// specialised payload fields. Only fields relevant to the event type
    /// are populated; the rest default to zero/null.
    /// </summary>
    public sealed class MatchEvent
    {
        // ------------------------------------------------------------------ //
        //  Core
        // ------------------------------------------------------------------ //

        /// <summary>What kind of event this is.</summary>
        public MatchEventType Type { get; init; }

        /// <summary>Round number when this event occurred.</summary>
        public int Round { get; init; }

        /// <summary>The unit who acted (thrower, checker, scorer, etc.).</summary>
        public Unit PrimaryUnit { get; init; }

        /// <summary>
        /// The unit who was affected, if any (catch target, check defender, etc.).
        /// </summary>
        public Unit SecondaryUnit { get; init; }

        // ------------------------------------------------------------------ //
        //  Combat payload
        // ------------------------------------------------------------------ //

        /// <summary>The full check result, if this is a combat event.</summary>
        public CheckResult? CheckResult { get; init; }

        /// <summary>The injury result, if an injury occurred.</summary>
        public InjuryResult? InjuryResult { get; init; }

        /// <summary>The injury severity (convenience copy from InjuryResult).</summary>
        public InjurySeverity InjurySeverity { get; init; }

        // ------------------------------------------------------------------ //
        //  Ball payload
        // ------------------------------------------------------------------ //

        /// <summary>The throw result, if this is a passing event.</summary>
        public ThrowResult? ThrowResult { get; init; }

        /// <summary>Distance of the throw in tiles (Manhattan), if applicable.</summary>
        public int ThrowDistance { get; init; }

        /// <summary>Grid cell where the ball landed or was picked up.</summary>
        public Vector2I? BallCell { get; init; }

        // ------------------------------------------------------------------ //
        //  Factories — one per event type for clean call sites
        // ------------------------------------------------------------------ //

        public static MatchEvent BallPickedUp(int round, Unit unit, Vector2I cell) =>
            new()
            {
                Type = MatchEventType.BallPickedUp,
                Round = round,
                PrimaryUnit = unit,
                BallCell = cell
            };

        public static MatchEvent BallDropped(int round, Unit unit, Vector2I cell) =>
            new()
            {
                Type = MatchEventType.BallDropped,
                Round = round,
                PrimaryUnit = unit,
                BallCell = cell
            };

        public static MatchEvent PassCompleted(int round, Unit thrower, Unit catcher,
                                               ThrowResult throwResult, int distance) =>
            new()
            {
                Type = MatchEventType.PassCompleted,
                Round = round,
                PrimaryUnit = thrower,
                SecondaryUnit = catcher,
                ThrowResult = throwResult,
                ThrowDistance = distance
            };

        public static MatchEvent PassAttempted(int round, Unit thrower,
                                               ThrowResult throwResult, int distance) =>
            new()
            {
                Type = MatchEventType.PassAttempted,
                Round = round,
                PrimaryUnit = thrower,
                ThrowResult = throwResult,
                ThrowDistance = distance
            };

        public static MatchEvent BallCaught(int round, Unit catcher) =>
            new()
            {
                Type = MatchEventType.BallCaught,
                Round = round,
                PrimaryUnit = catcher
            };

        public static MatchEvent TouchdownScored(int round, Unit scorer) =>
            new()
            {
                Type = MatchEventType.TouchdownScored,
                Round = round,
                PrimaryUnit = scorer
            };

        public static MatchEvent CheckAttempted(int round, Unit attacker, Unit defender,
                                                CheckResult result) =>
            new()
            {
                Type = MatchEventType.CheckAttempted,
                Round = round,
                PrimaryUnit = attacker,
                SecondaryUnit = defender,
                CheckResult = result
            };

        public static MatchEvent CheckDodged(int round, Unit defender, Unit attacker,
                                             CheckResult result) =>
            new()
            {
                Type = MatchEventType.CheckDodged,
                Round = round,
                PrimaryUnit = defender,
                SecondaryUnit = attacker,
                CheckResult = result
            };

        public static MatchEvent InjuryInflicted(int round, Unit inflicter, Unit victim,
                                                 InjuryResult injuryResult) =>
            new()
            {
                Type = MatchEventType.InjuryInflicted,
                Round = round,
                PrimaryUnit = inflicter,
                SecondaryUnit = victim,
                InjuryResult = injuryResult,
                InjurySeverity = injuryResult.Severity
            };

        public static MatchEvent InjurySustained(int round, Unit victim, Unit inflicter,
                                                 InjuryResult injuryResult) =>
            new()
            {
                Type = MatchEventType.InjurySustained,
                Round = round,
                PrimaryUnit = victim,
                SecondaryUnit = inflicter,
                InjuryResult = injuryResult,
                InjurySeverity = injuryResult.Severity
            };

        public static MatchEvent ElectrocutionSurvived(int round, Unit unit,
                                                       InjuryResult injuryResult) =>
            new()
            {
                Type = MatchEventType.ElectrocutionSurvived,
                Round = round,
                PrimaryUnit = unit,
                InjuryResult = injuryResult,
                InjurySeverity = injuryResult.Severity
            };

        public static MatchEvent UnitKnockedOut(int round, Unit unit) =>
            new()
            {
                Type = MatchEventType.UnitKnockedOut,
                Round = round,
                PrimaryUnit = unit
            };

        public static MatchEvent UnitDied(int round, Unit unit) =>
            new()
            {
                Type = MatchEventType.UnitDied,
                Round = round,
                PrimaryUnit = unit
            };

        public static MatchEvent ActivationCompleted(int round, Unit unit) =>
            new()
            {
                Type = MatchEventType.ActivationCompleted,
                Round = round,
                PrimaryUnit = unit
            };

        // ------------------------------------------------------------------ //
        //  Display
        // ------------------------------------------------------------------ //

        public override string ToString() => Type switch
        {
            MatchEventType.TouchdownScored => $"[R{Round}] TOUCHDOWN: {PrimaryUnit.Stats.PlayerName}",
            MatchEventType.PassCompleted => $"[R{Round}] PASS: {PrimaryUnit.Stats.PlayerName} → {SecondaryUnit.Stats.PlayerName} ({ThrowDistance} tiles)",
            MatchEventType.CheckAttempted => $"[R{Round}] CHECK: {PrimaryUnit.Stats.PlayerName} vs {SecondaryUnit.Stats.PlayerName} → {CheckResult?.Outcome}",
            MatchEventType.CheckDodged => $"[R{Round}] DODGE: {PrimaryUnit.Stats.PlayerName} evaded {SecondaryUnit.Stats.PlayerName}",
            MatchEventType.InjuryInflicted => $"[R{Round}] INJURY: {PrimaryUnit.Stats.PlayerName} → {SecondaryUnit.Stats.PlayerName} ({InjurySeverity})",
            MatchEventType.UnitKnockedOut => $"[R{Round}] KO: {PrimaryUnit.Stats.PlayerName}",
            MatchEventType.UnitDied => $"[R{Round}] DEATH: {PrimaryUnit.Stats.PlayerName}",
            MatchEventType.BallPickedUp => $"[R{Round}] PICKUP: {PrimaryUnit.Stats.PlayerName}",
            MatchEventType.ElectrocutionSurvived => $"[R{Round}] ELECTROCUTED: {PrimaryUnit.Stats.PlayerName} ({InjurySeverity})",
            _ => $"[R{Round}] {Type}: {PrimaryUnit?.Stats.PlayerName}"
        };
    }
}