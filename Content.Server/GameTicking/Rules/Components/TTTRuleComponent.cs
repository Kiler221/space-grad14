// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.GameTicking.Rules;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking.Rules.Components;

/// <summary>
///     Trouble in the Town game rule. Terrorists (thief antags) must kill every
///     peaceful citizen, the citizens must find and kill every terrorist, and if
///     the timer runs out the citizens win.
/// </summary>
[RegisterComponent, Access(typeof(TTTRuleSystem))]
public sealed partial class TTTRuleComponent : Component
{
    /// <summary>
    ///     How often the win conditions are evaluated.
    /// </summary>
    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan? NextCheck;

    /// <summary>
    ///     Maximum length of a round. When it elapses, the citizens win.
    /// </summary>
    [DataField]
    public TimeSpan RoundDuration = TimeSpan.FromMinutes(10);

    [DataField]
    public TimeSpan? RoundStartTime;

    /// <summary>
    ///     Kit selection menu given to every terrorist on spawn.
    /// </summary>
    [DataField]
    public EntProtoId KitSelectorProto = "TTTTerroristKitSelector";

    /// <summary>
    ///     Action granted to terrorists that (re)opens the kit-selection menu. It is bound to the
    ///     selector entity, so it is removed automatically once the kit is chosen.
    /// </summary>
    [DataField]
    public EntProtoId KitActionProto = "ActionOpenTTTKit";

    /// <summary>
    ///     Backpack equipped on a terrorist if they spawned without one, so the chosen kit has
    ///     somewhere to go. Regular citizens are not given a backpack.
    /// </summary>
    [DataField]
    public EntProtoId TerroristBackpackProto = "ClothingBackpack";

    /// <summary>
    ///     Prefilled bag given to officers on spawn (fixed loadout, no selection).
    /// </summary>
    [DataField]
    public EntProtoId OfficerBackpackProto = "TTTOfficerBackpack";

    /// <summary>
    ///     How many terrorists were assigned this round. Win conditions based on
    ///     killing are only evaluated once at least one terrorist exists, so an
    ///     empty selection cannot instantly end the round.
    /// </summary>
    [DataField]
    public int TotalTerrorists;

    /// <summary>
    ///     Set once the round has ended so the outcome is only announced once.
    /// </summary>
    [DataField]
    public bool Finished;
}
