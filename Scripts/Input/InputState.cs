namespace CrushDeluxe.Input
{
    /// <summary>
    /// All possible states of the player input state machine.
    ///
    /// Transitions:
    ///
    ///   Idle
    ///     → UnitSelected          (player clicks an activatable unit)
    ///
    ///   UnitSelected
    ///     → Idle                  (player clicks elsewhere / presses cancel)
    ///     → MovePending           (player chooses Move action)
    ///     → CheckPending          (player chooses Check action)
    ///     → ThrowPending          (player chooses Throw action, unit has ball)
    ///     → DispenserPending      (player chooses Open Dispenser action)
    ///     → Idle                  (player chooses End Activation)
    ///
    ///   MovePending
    ///     → UnitSelected          (player cancels, or move completes)
    ///     → JumpPending           (player chooses Jump sub-mode)
    ///     → DodgePending          (move enters a threat zone exit — RF check fires)
    ///
    ///   JumpPending
    ///     → UnitSelected          (jump completes or is cancelled)
    ///
    ///   DodgePending
    ///     → UnitSelected          (dodge resolved — success or failure)
    ///
    ///   CheckPending
    ///     → DefenderDodgePending  (player clicks a valid target)
    ///     → UnitSelected          (cancelled)
    ///
    ///   DefenderDodgePending
    ///     → CheckResolutionPending (defender decides: dodge or stand firm)
    ///
    ///   CheckResolutionPending
    ///     → UnitSelected          (check fully resolved)
    ///
    ///   ThrowPending
    ///     → UnitSelected          (throw resolves — caught, scattered, or cancelled)
    ///
    ///   DispenserPending
    ///     → UnitSelected          (dispenser opened — ball found or electrocuted)
    /// </summary>
    public enum InputState
    {
        /// <summary>
        /// No unit selected. Waiting for the active team's player to
        /// click an activatable unit.
        /// </summary>
        Idle,

        /// <summary>
        /// A unit is selected and its action menu is showing.
        /// Waiting for the player to choose an action or cancel.
        /// </summary>
        UnitSelected,

        /// <summary>
        /// The player has chosen to walk. Reachable tiles are highlighted.
        /// Waiting for destination click.
        /// </summary>
        MovePending,

        /// <summary>
        /// The player has chosen to jump (uses JP). Jump-reachable tiles
        /// are highlighted. Waiting for destination click.
        /// </summary>
        JumpPending,

        /// <summary>
        /// The active unit is leaving a threat zone during a move.
        /// One or more adjacent enemies may fire RF reactions.
        /// Waiting for each reaction to resolve before the move completes.
        /// </summary>
        DodgePending,

        /// <summary>
        /// The player has chosen to initiate a check.
        /// Valid adjacent enemy targets are highlighted.
        /// Waiting for target click.
        /// </summary>
        CheckPending,

        /// <summary>
        /// A check has been declared. Waiting for the defending player
        /// (or AI) to decide: attempt dodge (DG roll) or stand firm (CH roll).
        /// </summary>
        DefenderDodgePending,

        /// <summary>
        /// Dodge decision made. Check (and injury, push) resolution is
        /// in progress. Waiting for animations to complete before returning
        /// to UnitSelected.
        /// </summary>
        CheckResolutionPending,

        /// <summary>
        /// The player has chosen to throw the B.A.L.L.
        /// Valid throw destinations are highlighted.
        /// Waiting for target cell click.
        /// </summary>
        ThrowPending,

        /// <summary>
        /// The player has chosen to open a dispenser.
        /// Valid adjacent dispensers are highlighted.
        /// Waiting for dispenser click.
        /// </summary>
        DispenserPending,
    }
}