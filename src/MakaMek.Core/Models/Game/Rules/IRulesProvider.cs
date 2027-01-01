using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Core.Models.Game.Rules;

public interface IRulesProvider
{
    Dictionary<PartLocation, int> GetStructureValues(int tonnage);

    /// <summary>
    /// Gets the modifier for the attacker's movement type
    /// </summary>
    int GetAttackerMovementModifier(MovementType movementType);

    /// <summary>
    /// Gets the modifier based on how many hexes the target has moved
    /// </summary>
    int GetTargetMovementModifier(int hexesMoved);

    /// <summary>
    /// Gets the number of levels a Death From Above attacker's feet are above the higher of the
    /// declared target hex and its approach hex during the Weapon Attack Phase. The value is the
    /// attacker's mid-air base, not its LOS top: line of sight then adds the unit's height
    /// (Total Warfare p. 150; BattleMech Manual p. 37 errata clarification).
    /// </summary>
    int GetDfaAirborneBaseOffset();

    /// <summary>
    /// Gets the per-type base modifier for a physical attack.
    /// Later milestones extend the table: DFA +0 (M3),
    /// physical weapons -1/-2 (M4), Club -1 (M5).
    /// </summary>
    int GetPhysicalAttackBaseModifier(PhysicalAttackType attackType);

    /// <summary>
    /// Gets the to-hit modifier a push receives for each damaged shoulder actuator
    /// (Total Warfare, p. 148). The total is this value multiplied by the number of damaged
    /// shoulder actuators across the attacker's arms.
    /// </summary>
    int GetPushDamagedShoulderModifier();

    /// <summary>
    /// Gets the final damage of a physical attack after actuator damage reduction.
    /// Punch base damage is one point per ten tons of the attacker's tonnage; kick base damage is
    /// one point per five tons. Base damage rounds up. Each reducing actuator halves the damage,
    /// with fractions rounded down to a minimum of one point.
    /// </summary>
    /// <param name="tonnage">The tonnage of the attacking unit.</param>
    /// <param name="attackType">The kind of physical attack.</param>
    /// <param name="reducingActuators">The number of damaged or missing actuators reducing the damage.</param>
    int GetPhysicalAttackDamage(int tonnage, PhysicalAttackType attackType, int reducingActuators);

    /// <summary>
    /// Gets the damage a successful charge deals to its target: one point per ten tons of the
    /// attacker's tonnage multiplied by the number of hexes moved before entering the target
    /// hex, with the result rounded up (Total Warfare, p. 148).
    /// </summary>
    /// <param name="attackerTonnage">The charging unit's tonnage.</param>
    /// <param name="hexesMoved">The hexes the attacker moved before entering the target hex.</param>
    int GetChargeDamage(int attackerTonnage, int hexesMoved);

    /// <summary>
    /// Gets the collision damage a successful charge deals to the attacker: one point per ten tons
    /// of the target's tonnage, rounded up (Total Warfare, p. 148).
    /// </summary>
    /// <param name="targetTonnage">The charged unit's tonnage.</param>
    int GetChargeCollisionDamage(int targetTonnage);

    /// <summary>
    /// Gets the damage a successful Death From Above deals to its target: three times the
    /// attacker's tonnage divided by ten, with the final result rounded up (Total Warfare, p. 150).
    /// </summary>
    /// <param name="attackerTonnage">The DFA attacker's tonnage.</param>
    int GetDfaDamage(int attackerTonnage);

    /// <summary>
    /// Gets the damage a successful Death From Above deals to the attacker's legs: one point per
    /// five tons of the attacker's tonnage, rounded up (Total Warfare, p. 150).
    /// </summary>
    /// <param name="attackerTonnage">The DFA attacker's tonnage.</param>
    int GetDfaAttackerDamage(int attackerTonnage);

    /// <summary>
    /// Gets the number of levels a missed Death From Above automatically falls: two (Total
    /// Warfare, p. 150).
    /// </summary>
    int GetDfaFallLevels();

    /// <summary>
    /// Gets the fixed facing roll used for the fall after a missed Death From Above. The roll maps
    /// to the rear column, so every hit location of the fall is rear (Total Warfare, p. 150).
    /// </summary>
    int GetDfaFallFacingRoll();

    /// <summary>
    /// Gets the to-hit modifier a Death From Above receives when it resolves against a replacement
    /// target instead of the originally declared one: +1 (Total Warfare, Initiative and
    /// Displacement).
    /// </summary>
    int GetDfaReplacementTargetModifier();

    /// <summary>
    /// Gets the piloting skill roll requirements a physical attack creates.
    /// A successful kick requires the target to roll; a missed kick requires the attacker to roll.
    /// </summary>
    /// <param name="attackType">The kind of physical attack.</param>
    /// <param name="isHit">Whether the attack hit.</param>
    /// <returns>
    /// The requirements in resolution order. Duplicates are preserved. Supported attack types
    /// without a requirement (currently Punch) return an empty list.
    /// </returns>
    /// <exception cref="NotSupportedException">The attack type is not supported yet.</exception>
    IReadOnlyList<PhysicalAttackPsrRequirement> GetPhysicalAttackPsrRequirements(
        PhysicalAttackType attackType,
        bool isHit);

    /// <summary>
    /// Selects which components of the attacking limb reduce the damage of a physical attack.
    /// A punch counts a missing upper or lower arm actuator as reducing damage, because many
    /// designs do not mount them; a kick counts only destroyed upper and lower leg actuators.
    /// </summary>
    /// <param name="attackType">The kind of physical attack.</param>
    /// <param name="limbComponents">
    /// The components mounted at the attacking limb. A component kind absent from the list is
    /// treated as not mounted.
    /// </param>
    /// <returns>The number of actuators that halve the damage.</returns>
    /// <exception cref="NotSupportedException">The attack type is not supported yet.</exception>
    int GetPhysicalAttackReducingActuators(
        PhysicalAttackType attackType,
        IReadOnlyCollection<LimbComponentState> limbComponents);

    /// <summary>
    /// Determines the hit location of a physical attack from its 1D6 location roll.
    /// </summary>
    /// <param name="attackType">The kind of physical attack.</param>
    /// <param name="roll">The 1D6 hit-location roll.</param>
    /// <param name="direction">The direction the attack enters the target's hex.</param>
    /// <returns>The part location that was hit.</returns>
    /// <exception cref="NotSupportedException">The attack type is not supported yet.</exception>
    PartLocation GetPhysicalAttackHitLocation(
        PhysicalAttackType attackType,
        int roll,
        HitDirection direction);

    /// <summary>
    /// Gets the modifier for firing at a specific rangeBracket bracket
    /// </summary>
    int GetRangeModifier(RangeBracket rangeBracketType, int rangeValue, int distance);

    /// <summary>
    /// Gets the to-hit modifier for a specific terrain type
    /// </summary>
    int GetTerrainToHitModifier(MakaMekTerrains terrainType);

    /// <summary>
    /// Gets the aimed shot modifier for targeting a specific body part
    /// </summary>
    /// <param name="targetLocation">The body part being targeted</param>
    /// <returns>The modifier value for aimed shots at the specified location</returns>
    int GetAimedShotModifier(PartLocation targetLocation);

    /// <summary>
    /// Gets the 2D6 roll values that result in a successful aimed shot
    /// </summary>
    /// <returns>Array of dice roll values that indicate aimed shot success</returns>
    int[] GetAimedShotSuccessValues();

    /// <summary>
    /// Gets the modifier for firing at a secondary target
    /// </summary>
    /// <param name="isFrontArc">Whether the target is in the front arc</param>
    /// <returns>The modifier value to apply</returns>
    int GetSecondaryTargetModifier(bool isFrontArc);

    /// <summary>
    /// Determines the hit location on a unit based on dice roll and attack direction
    /// </summary>
    /// <param name="diceResult">The 2D6 roll result determining hit location</param>
    /// <param name="attackDirection">The direction from which the attack is coming</param>
    /// <returns>The part location that was hit</returns>
    PartLocation GetHitLocation(int diceResult, HitDirection attackDirection);

    /// <summary>
    /// Determines the hit location for a punch.
    /// </summary>
    /// <param name="diceResult">The 1D6 roll result determining hit location</param>
    /// <param name="attackDirection">
    /// Which column to roll on, taken from the direction the attack enters the target's hex
    /// relative to the target's own facing, not from the attacker's arc. A punch thrown from a
    /// side arc that enters the target's front or rear rolls on the front/rear column.
    /// </param>
    /// <returns>The part location that was hit</returns>
    PartLocation GetPunchHitLocation(int diceResult, HitDirection attackDirection);

    /// <summary>
    /// Determines the hit location for a kick, which always strikes a leg.
    /// </summary>
    /// <param name="diceResult">The 1D6 roll result determining hit location</param>
    /// <param name="attackDirection">
    /// Which column to roll on, taken the same way as for a punch. On the side columns the near
    /// leg is the one on the struck side.
    /// </param>
    /// <returns>The leg that was hit</returns>
    PartLocation GetKickHitLocation(int diceResult, HitDirection attackDirection);

    /// <summary>
    /// Determines how many missiles hit the target based on the cluster hit table
    /// </summary>
    /// <param name="diceResult">The 2D6 roll result</param>
    /// <param name="weaponSize">The total number of missiles in the weapon (Clusters * ClusterSize)</param>
    /// <returns>The number of missiles that hit the target</returns>
    int GetClusterHits(int diceResult, int weaponSize);

    /// <summary>
    /// Determines the new facing direction after a fall based on a die roll
    /// </summary>
    /// <param name="roll">The D6 roll result (1-6)</param>
    /// <param name="currentFacing">The unit's current facing direction</param>
    /// <returns>The new facing direction after the fall</returns>
    HexDirection GetFacingAfterFall(int roll, HexDirection currentFacing);

    /// <summary>
    /// Determines the attack direction for hit location purposes after a fall
    /// </summary>
    /// <param name="roll">The D6 roll result (1-6)</param>
    /// <returns>The attack direction for hit location determination</returns>
    HitDirection GetAttackDirectionAfterFall(int roll);

    /// <summary>
    /// Gets the MASC activation failure threshold for a consecutive-use tier. A 2D6 activation
    /// roll succeeds only when it is greater than the threshold; tier 4's threshold of 12 makes
    /// failure automatic (Total Warfare, pp. 137-138).
    /// </summary>
    /// <param name="consecutiveUseTier">The activation tier, from 0 through 4.</param>
    /// <returns>The highest roll that fails.</returns>
    int GetMascFailureThreshold(int consecutiveUseTier);

    /// <summary>
    /// Gets the heat points generated by movement based on a movement type and points spent
    /// </summary>
    /// <param name="movementType">The type of movement used</param>
    /// <param name="movementPointSpent">The number of movement points spent</param>
    /// <returns>Heat points generated by movement</returns>
    int GetMovementHeatPoints(MovementType movementType, int movementPointSpent);

    int GetPilotingSkillRollModifier(PilotingSkillRollType psrType);

    /// <summary>
    /// Determines whether a PSR is required for the given roll type,
    /// or if it results in an automatic fall (e.g. GyroDestroyed, LegDestroyed).
    /// </summary>
    /// <param name="rollType">The piloting skill roll type to check</param>
    /// <returns>True if a PSR roll is required; false if it is an automatic fall</returns>
    bool RequiresPilotingSkillRoll(PilotingSkillRollType rollType);

    int GetHeavyDamageThreshold();

    /// <summary>
    /// Gets the deepest drop a displaced unit can take without an automatic fall. A displacement
    /// that drops the unit by more levels is resolved as an accidental fall from above
    /// (Total Warfare, p. 148, 151-152).
    /// </summary>
    int GetMaxDisplacementDropWithoutAutomaticFall();

    /// <summary>
    /// Gets the target number needed to avoid shutdown at a specific heat level
    /// </summary>
    /// <param name="heatLevel">The current heat level</param>
    /// <returns>
    /// The 2D6 target number to avoid shutdown:
    /// - 0: Always successful (heat less than 14)
    /// - 4: Avoid on 4+ (heat 14-17)
    /// - 6: Avoid on 6+ (heat 18-21)
    /// - 8: Avoid on 8+ (heat 22-25)
    /// - 10: Avoid on 10+ (heat 26-29)
    /// - 13: Impossible roll, automatic shutdown (heat >= 30)
    /// </returns>
    int GetHeatShutdownAvoidNumber(int heatLevel);

    /// <summary>
    /// Gets the to-hit modifier for firing weapons while prone
    /// </summary>
    /// <returns>The modifier value to apply when a mech is prone and firing</returns>
    int GetProneFiringModifier();

    /// <summary>
    /// Gets the target number needed to avoid ammo explosion at a specific heat level
    /// </summary>
    /// <param name="heatLevel">The current heat level</param>
    /// <returns>
    /// The 2D6 target number to avoid ammo explosion:
    /// - 0: No explosion check needed (heat less than 19)
    /// - 4: Avoid on 4+ (heat 19-22)
    /// - 6: Avoid on 6+ (heat 23-27)
    /// - 8: Avoid on 8+ (heat 28+)
    /// </returns>
    int GetHeatAmmoExplosionAvoidNumber(int heatLevel);

    /// <summary>
    /// Gets the maximum external heat points that can be applied to a unit per turn
    /// </summary>
    /// <returns>The external heat cap (typically 15 for Classic BattleTech)</returns>
    int GetExternalHeatCap();

    /// <summary>
    /// Gets the maximum water heat dissipation bonus
    /// </summary>
    /// <returns>The water heat dissipation cap</returns>
    int GetWaterHeatDissipationCap();

    /// <summary>
    /// Gets the to-hit modifier for a target with partial cover
    /// </summary>
    /// <returns>The modifier value for partial cover</returns>
    int GetPartialCoverModifier();

    /// <summary>
    /// Determines if a target unit has partial cover from terrain.
    /// Partial cover occurs when terrain blocks LOS to the lower portion of a standing mech.
    /// </summary>
    /// <param name="targetUnit">The unit being targeted</param>
    /// <param name="losResult">The line of sight calculation result</param>
    /// <returns>True if the target has partial cover, false otherwise</returns>
    bool HasPartialCover(IUnit targetUnit, LineOfSightResult losResult);

    /// <summary>
    /// Determines if partial cover protects a given hit location.
    /// Partial cover protects the lower body (legs) of a mech.
    /// </summary>
    /// <param name="location">The hit location to check</param>
    /// <returns>True if the location can be covered by partial cover, false otherwise</returns>
    bool CanPartBeCovered(PartLocation location);

    /// <summary>
    /// Gets the piloting skill roll modifier based on water depth.
    /// </summary>
    /// <param name="waterDepth">The water depth level (1, 2, or 3+)</param>
    /// <returns>
    /// The modifier value:
    /// - Depth 1: -1
    /// - Depth 2: 0
    /// - Depth 3+: +1
    /// </returns>
    int GetWaterDepthModifier(int waterDepth);

    /// <summary>
    /// Calculates the total falling damage for a fall that ends in a hex with water.
    /// The damage formula for water falls (impact splitting into stages, halving and rounding)
    /// is rules-set specific: TW p. 57 splits the fall into the impact with the water surface
    /// (only when the fall starts above it) and the impact with the hex bottom, halving each
    /// (round down); other rules sets may apply a single halved total. Officially clarified
    /// on the BattleTech forums (Hammer, 2026-01-22): "When a 'Mech takes falling damage in
    /// a Depth 1 hex or deeper, the falling damage is divided by 2."
    /// Callers pass the per-level damage (ceil(tonnage/10)) and the total number of levels
    /// fallen, down to the hex bottom.
    /// </summary>
    /// <param name="perLevelDamage">The damage per fallen level, ceil(tonnage/10)</param>
    /// <param name="levelsFallen">
    /// The total number of levels the unit fell, down to the hex bottom (0 for a fall in place)
    /// </param>
    /// <param name="waterDepth">The water depth of the hex where the fall happens</param>
    /// <returns>The total falling damage after the rules-set specific water reduction</returns>
    int CalculateFallingDamageInWater(int perLevelDamage, int levelsFallen, int waterDepth);

    /// <summary>
    /// Gets the piloting skill roll modifier based on the number of hexes moved before skidding.
    /// </summary>
    /// <param name="hexesMoved">The number of hexes moved before the skid turn</param>
    /// <returns>The modifier value for the skid PSR based on hexes moved</returns>
    int GetSkidModifier(int hexesMoved);

    /// <summary>
    /// Gets the to-hit modifier for a prone target.
    /// Total Warfare: -2 when attacking from an adjacent hex; +1 from all other hexes.
    /// </summary>
    /// <param name="distance">Distance between attacker and target in hexes</param>
    /// <returns>The modifier value to apply</returns>
    int GetProneTargetModifier(int distance);
}