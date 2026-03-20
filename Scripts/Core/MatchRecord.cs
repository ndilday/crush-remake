using System;
using System.Collections.Generic;
using System.Linq;
using CrushDeluxe.Units;

namespace CrushDeluxe.Core
{
    // ------------------------------------------------------------------ //
    //  Per-Unit Stats
    // ------------------------------------------------------------------ //

    /// <summary>
    /// Accumulated statistics for a single unit over the course of a match.
    /// Derived from the event log by MatchRecord.Calculate().
    /// </summary>
    public class UnitMatchStats
    {
        public Unit Unit { get; init; }
        public string PlayerName => Unit.Stats.PlayerName;

        // Ball
        public int BallPickups { get; set; } = 0;
        public int PassesAttempted { get; set; } = 0;
        public int PassesCompleted { get; set; } = 0;
        public int CatchesCompleted { get; set; } = 0;
        public int TouchdownsScored { get; set; } = 0;
        public int LongestPass { get; set; } = 0;

        // Combat
        public int ChecksAttempted { get; set; } = 0;
        public int ChecksLanded { get; set; } = 0; // Any result that knocked defender down
        public int DodgesAttempted { get; set; } = 0;
        public int DodgesSucceeded { get; set; } = 0;
        public int InjuriesInflicted { get; set; } = 0;
        public int StunsInflicted { get; set; } = 0;
        public int KOsInflicted { get; set; } = 0;
        public int DeathsInflicted { get; set; } = 0;
        public int TimesKnockedDown { get; set; } = 0;
        public int TimesStunned { get; set; } = 0;

        // Survival
        public bool SurvivedMatch { get; set; } = true;
        public bool WasOnWinningTeam { get; set; } = false;

        // Computed award scores (set by MatchRecord.Calculate())
        public int MVPScore { get; set; } = 0;
        public int MEPScore { get; set; } = 0;

        // XP awarded (set by MatchRecord.Calculate())
        public int GeneralXPEarned { get; set; } = 0;

        /// <summary>
        /// Per-stat XP earned. Key is the stat name (e.g. "CH", "HD").
        /// </summary>
        public Dictionary<StatXPTarget, int> StatXPEarned { get; } = new();

        /// <summary>Total XP earned (general + all stat XP).</summary>
        public int TotalXPEarned =>
            GeneralXPEarned + StatXPEarned.Values.Sum();

        public void AddStatXP(StatXPTarget target, int amount)
        {
            if (target == StatXPTarget.None || amount <= 0)
                return;
            StatXPEarned.TryGetValue(target, out int current);
            StatXPEarned[target] = current + amount;
        }

        public override string ToString() =>
            $"{PlayerName}: TD={TouchdownsScored} Pass={PassesCompleted}/{PassesAttempted} " +
            $"Checks={ChecksLanded}/{ChecksAttempted} Injuries={InjuriesInflicted} " +
            $"XP={TotalXPEarned} (General={GeneralXPEarned})";
    }

    // ------------------------------------------------------------------ //
    //  Match Record
    // ------------------------------------------------------------------ //

    /// <summary>
    /// Complete record of a finished match: the event log, per-unit stats,
    /// match-level awards (MVP, MEP), and computed XP.
    ///
    /// Built by GameManager during the match (event log) and finalised at
    /// match end (Calculate()). Passed to LeagueManager for persistence.
    /// </summary>
    public class MatchRecord
    {
        // ------------------------------------------------------------------ //
        //  Core result
        // ------------------------------------------------------------------ //

        /// <summary>High-level match outcome (winner, scores, reason).</summary>
        public MatchResult Result { get; init; }

        /// <summary>The XP award table used for this match.</summary>
        public XPAwardTable AwardTable { get; init; }

        // ------------------------------------------------------------------ //
        //  Event log
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Ordered log of every discrete event during the match.
        /// Append to this during the match via RecordEvent().
        /// </summary>
        public List<MatchEvent> EventLog { get; } = new();

        /// <summary>Appends an event to the log.</summary>
        public void RecordEvent(MatchEvent e) => EventLog.Add(e);

        // ------------------------------------------------------------------ //
        //  Per-unit stats (populated by Calculate())
        // ------------------------------------------------------------------ //

        /// <summary>Stats per unit, keyed by unit reference.</summary>
        public Dictionary<Unit, UnitMatchStats> UnitStats { get; } = new();

        // ------------------------------------------------------------------ //
        //  Match awards (populated by Calculate())
        // ------------------------------------------------------------------ //

        /// <summary>The MVP of the match (highest MVP score).</summary>
        public Unit MVP { get; private set; }

        /// <summary>The Most Exciting Player (highest MEP score).</summary>
        public Unit MEP { get; private set; }

        // ------------------------------------------------------------------ //
        //  Calculate
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Derives per-unit stats from the event log, computes MVP/MEP,
        /// and applies XP awards. Call once at match end before handing
        /// to LeagueManager.
        /// </summary>
        public void Calculate(int winningTeamIndex)
        {
            AccumulateCounters();
            ApplyMatchLevelFlags(winningTeamIndex);
            ComputeAwardScores();
            DetermineAwardWinners();
            ApplyXP();
        }

        // ------------------------------------------------------------------ //
        //  Private: counter accumulation
        // ------------------------------------------------------------------ //

        private void AccumulateCounters()
        {
            foreach (MatchEvent e in EventLog)
            {
                UnitMatchStats primary = GetOrCreate(e.PrimaryUnit);
                UnitMatchStats secondary = e.SecondaryUnit != null
                                        ? GetOrCreate(e.SecondaryUnit)
                                        : null;

                switch (e.Type)
                {
                    case MatchEventType.BallPickedUp:
                        primary.BallPickups++;
                        break;

                    case MatchEventType.PassAttempted:
                        primary.PassesAttempted++;
                        if (e.ThrowDistance > primary.LongestPass)
                            primary.LongestPass = e.ThrowDistance;
                        break;

                    case MatchEventType.PassCompleted:
                        primary.PassesAttempted++;
                        primary.PassesCompleted++;
                        if (e.ThrowDistance > primary.LongestPass)
                            primary.LongestPass = e.ThrowDistance;
                        break;

                    case MatchEventType.BallCaught:
                        primary.CatchesCompleted++;
                        break;

                    case MatchEventType.TouchdownScored:
                        primary.TouchdownsScored++;
                        break;

                    case MatchEventType.CheckAttempted:
                        primary.ChecksAttempted++;
                        var outcome = e.CheckResult?.Outcome;
                        if (outcome == CheckOutcome.DefenderDown ||
                            outcome == CheckOutcome.DefenderKnockedBack)
                            primary.ChecksLanded++;
                        break;

                    case MatchEventType.CheckDodged:
                        primary.DodgesAttempted++;
                        primary.DodgesSucceeded++;
                        break;

                    case MatchEventType.InjuryInflicted:
                        primary.InjuriesInflicted++;
                        switch (e.InjurySeverity)
                        {
                            case InjurySeverity.Stunned: primary.StunsInflicted++; break;
                            case InjurySeverity.KnockedOut: primary.KOsInflicted++; break;
                            case InjurySeverity.Dead: primary.DeathsInflicted++; break;
                        }
                        break;

                    case MatchEventType.InjurySustained:
                        switch (e.InjurySeverity)
                        {
                            case InjurySeverity.Stunned: primary.TimesStunned++; break;
                            case InjurySeverity.KnockedOut:
                            case InjurySeverity.Dead: primary.TimesKnockedDown++; break;
                            default: primary.TimesKnockedDown++; break;
                        }
                        break;

                    case MatchEventType.UnitKnockedOut:
                    case MatchEventType.UnitDied:
                        primary.SurvivedMatch = false;
                        break;
                }
            }
        }

        private void ApplyMatchLevelFlags(int winningTeamIndex)
        {
            foreach (var (unit, stats) in UnitStats)
                stats.WasOnWinningTeam = (unit.TeamIndex == winningTeamIndex);
        }

        // ------------------------------------------------------------------ //
        //  Private: award scores
        // ------------------------------------------------------------------ //

        private void ComputeAwardScores()
        {
            if (AwardTable == null) return;

            foreach (var (_, stats) in UnitStats)
            {
                stats.MVPScore =
                    (stats.TouchdownsScored * AwardTable.MVPTouchdownWeight) +
                    (stats.PassesCompleted * AwardTable.MVPPassWeight) +
                    (stats.InjuriesInflicted * AwardTable.MVPInjuryWeight);

                stats.MEPScore =
                    (stats.TouchdownsScored * AwardTable.MEPTouchdownWeight) +
                    (stats.PassesCompleted * AwardTable.MEPPassWeight) +
                    (stats.InjuriesInflicted * AwardTable.MEPInjuryWeight);
            }
        }

        private void DetermineAwardWinners()
        {
            Unit mvpUnit = null; int mvpScore = -1;
            Unit mepUnit = null; int mepScore = -1;

            foreach (var (unit, stats) in UnitStats)
            {
                if (stats.MVPScore > mvpScore) { mvpScore = stats.MVPScore; mvpUnit = unit; }
                if (stats.MEPScore > mepScore) { mepScore = stats.MEPScore; mepUnit = unit; }
            }

            MVP = mvpUnit;
            MEP = mepUnit;
        }

        // ------------------------------------------------------------------ //
        //  Private: XP application
        // ------------------------------------------------------------------ //

        private void ApplyXP()
        {
            if (AwardTable == null) return;

            // Per-event XP
            foreach (MatchEvent e in EventLog)
            {
                XPAward award = AwardTable.GetAward(e.Type);
                if (award == null) continue;

                UnitMatchStats primary = GetOrCreate(e.PrimaryUnit);

                // Conditionals
                if (award.RequireStunOrWorse &&
                    e.InjurySeverity < InjurySeverity.Stunned)
                    continue;

                if (e.Type == MatchEventType.PassCompleted &&
                    e.ThrowDistance < award.MinThrowDistance)
                    continue;

                // Multiplier for long passes
                int multiplier = 1;
                if (e.Type == MatchEventType.PassCompleted &&
                    e.ThrowDistance >= award.LongPassThreshold)
                    multiplier = award.LongPassMultiplier;

                primary.GeneralXPEarned += award.GeneralXP * multiplier;
                primary.AddStatXP(award.StatTarget, award.StatXP * multiplier);

                // Secondary unit XP
                if (e.SecondaryUnit != null && (award.SecondaryGeneralXP > 0 ||
                                                award.SecondaryStatXP > 0))
                {
                    UnitMatchStats sec = GetOrCreate(e.SecondaryUnit);
                    sec.GeneralXPEarned += award.SecondaryGeneralXP;
                    sec.AddStatXP(award.SecondaryStatTarget, award.SecondaryStatXP);
                }
            }

            // Match-level bonuses
            foreach (var (unit, stats) in UnitStats)
            {
                if (stats.WasOnWinningTeam)
                    stats.GeneralXPEarned += AwardTable.WinBonus;

                if (stats.SurvivedMatch)
                    stats.GeneralXPEarned += AwardTable.SurvivalBonus;
            }

            // MVP / MEP bonuses
            if (MVP != null) GetOrCreate(MVP).GeneralXPEarned += AwardTable.MVPBonus;
            if (MEP != null && MEP != MVP)
                GetOrCreate(MEP).GeneralXPEarned += AwardTable.MEPBonus;
        }

        // ------------------------------------------------------------------ //
        //  Helpers
        // ------------------------------------------------------------------ //

        private UnitMatchStats GetOrCreate(Unit unit)
        {
            if (!UnitStats.TryGetValue(unit, out UnitMatchStats stats))
            {
                stats = new UnitMatchStats { Unit = unit };
                UnitStats[unit] = stats;
            }
            return stats;
        }

        // ------------------------------------------------------------------ //
        //  Summary
        // ------------------------------------------------------------------ //

        public string Summary()
        {
            var lines = new System.Text.StringBuilder();
            lines.AppendLine($"=== Match Record: {Result} ===");
            lines.AppendLine($"Events logged: {EventLog.Count}");
            lines.AppendLine($"MVP: {MVP?.Stats.PlayerName ?? "None"}");
            lines.AppendLine($"MEP: {MEP?.Stats.PlayerName ?? "None"}");
            lines.AppendLine("--- Unit Stats ---");
            foreach (var (_, stats) in UnitStats.OrderByDescending(s => s.Value.TotalXPEarned))
                lines.AppendLine($"  {stats}");
            return lines.ToString();
        }
    }
}