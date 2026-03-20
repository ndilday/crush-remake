namespace CrushDeluxe.Units
{
    /// <summary>
    /// Describes whether a unit is standing or on the ground, and if so,
    /// how badly — governing what happens on their next activation.
    ///
    /// State transition diagram:
    ///
    ///   [Upright]
    ///      |  knocked down (check result +21 to +40)
    ///      v
    ///   [KnockedDown] -----> next activation: stand up (AP = 0) --> [Upright]
    ///      |  stunned (check result >= +41, or injury table)
    ///      v
    ///   [Stunned] ---------> next activation: skipped, downgrade --> [KnockedDown]
    ///                            activation after that: stand up (AP = 0) --> [Upright]
    ///
    /// KO and death are tracked separately on UnitStats (IsKnockedOut / IsDead)
    /// as they remove the unit from the pitch entirely.
    /// </summary>
    public enum ProneState
    {
        /// <summary>
        /// Unit is standing and can act normally this activation.
        /// </summary>
        Upright,

        /// <summary>
        /// Unit is on the ground. Their entire next activation is consumed
        /// standing up — CurrentAP is set to 0 and ProneState returns to Upright.
        /// </summary>
        KnockedDown,

        /// <summary>
        /// Unit is on the ground and dazed. Their next activation is skipped
        /// entirely and ProneState downgrades to KnockedDown. The activation
        /// after that they stand up as normal.
        /// </summary>
        Stunned,
    }
}