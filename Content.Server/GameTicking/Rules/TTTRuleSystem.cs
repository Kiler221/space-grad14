// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.SetSelector;
using Content.Server.Antag;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.Roles;
using Content.Server.RoundEnd;
using Content.Server.Station.Systems;
using Content.Shared.GameTicking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Robust.Shared.Timing;

namespace Content.Server.GameTicking.Rules;

/// <summary>
///     "Trouble in the Town" game rule. Terrorists win by killing every citizen,
///     citizens win by killing every terrorist or by surviving until the timer runs out.
/// </summary>
public sealed class TTTRuleSystem : GameRuleSystem<TTTRuleComponent>
{
    [Dependency] private readonly AntagSelectionSystem _antag = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly RoundEndSystem _roundEnd = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TTTRuleComponent, AfterAntagEntitySelectedEvent>(AfterAntagSelected);
        SubscribeLocalEvent<TTTTerroristRoleComponent, GetBriefingEvent>(OnGetBriefing);
    }

    protected override void Started(EntityUid uid, TTTRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);

        component.RoundStartTime = _timing.CurTime;
        component.NextCheck = _timing.CurTime + component.CheckInterval;
    }

    protected override void ActiveTick(EntityUid uid, TTTRuleComponent component, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        if (component.Finished)
            return;

        if (component.NextCheck is not { } nextCheck || nextCheck > _timing.CurTime)
            return;

        component.NextCheck = _timing.CurTime + component.CheckInterval;

        // Citizens win if the round timer runs out.
        if (component.RoundStartTime is { } start && _timing.CurTime - start >= component.RoundDuration)
        {
            EndRound((uid, component), TTTOutcome.CitizensWin);
            return;
        }

        // Do not evaluate kill-based conditions until at least one terrorist exists,
        // otherwise the round would end instantly before selection happens.
        if (component.TotalTerrorists <= 0)
            return;

        CountAlive(out var terrorists, out var citizens);

        if (terrorists == 0 && citizens == 0)
            EndRound((uid, component), TTTOutcome.Draw);
        else if (terrorists == 0)
            EndRound((uid, component), TTTOutcome.CitizensWin);
        else if (citizens == 0)
            EndRound((uid, component), TTTOutcome.TerroristsWin);
    }

    private void AfterAntagSelected(Entity<TTTRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        ent.Comp.TotalTerrorists++;

        var mob = args.EntityUid;

        _antag.SendBriefing(mob, Loc.GetString("ttt-terrorist-role-greeting"), Color.Red, null);

        // Give the terrorist their kit selection menu and open it right away.
        var selector = Spawn(ent.Comp.KitSelectorProto, _transform.GetMapCoordinates(mob));
        _hands.TryPickupAnyHand(mob, selector);
        _ui.OpenUi(selector, SetSelectorUIKey.Key, mob);
    }

    private void OnGetBriefing(Entity<TTTTerroristRoleComponent> role, ref GetBriefingEvent args)
    {
        args.Append(Loc.GetString("ttt-terrorist-role-greeting"));
    }

    private void CountAlive(out int terrorists, out int citizens)
    {
        terrorists = 0;
        citizens = 0;

        var query = EntityQueryEnumerator<HumanoidAppearanceComponent, MindContainerComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out _, out var mindContainer, out _))
        {
            if (!_mobState.IsAlive(uid))
                continue;

            if (mindContainer.Mind is not { } mindId)
                continue;

            if (HasComp<TTTTerroristRoleComponent>(mindId))
                terrorists++;
            else
                citizens++;
        }
    }

    /// <summary>
    ///     Pure win-condition evaluation over the set of currently alive players' roles.
    ///     Terrorists win only once every citizen is dead; citizens win once every terrorist
    ///     is dead. While both sides still have someone alive there is no winner yet.
    /// </summary>
    public static TTTRoleType? EvaluateRoundOutcome(IEnumerable<TTTRoleType> aliveRoles)
    {
        var terrorists = 0;
        var citizens = 0;

        foreach (var role in aliveRoles)
        {
            if (role == TTTRoleType.Traitor)
                terrorists++;
            else
                citizens++;
        }

        if (terrorists > 0 && citizens == 0)
            return TTTRoleType.Traitor;

        if (citizens > 0 && terrorists == 0)
            return TTTRoleType.Innocent;

        return null;
    }

    private void EndRound(Entity<TTTRuleComponent> ent, TTTOutcome outcome)
    {
        if (ent.Comp.Finished)
            return;

        ent.Comp.Finished = true;

        var message = outcome switch
        {
            TTTOutcome.TerroristsWin => "ttt-terrorists-win",
            TTTOutcome.CitizensWin => "ttt-citizens-win",
            _ => "ttt-draw",
        };

        foreach (var station in _station.GetStations())
        {
            _chat.DispatchStationAnnouncement(station, Loc.GetString(message), colorOverride: Color.Red);
        }

        _roundEnd.EndRound();
    }

    private enum TTTOutcome
    {
        TerroristsWin,
        CitizensWin,
        Draw,
    }
}

/// <summary>
///     Role sides used when evaluating a TTT round outcome. Officers count as citizens.
/// </summary>
public enum TTTRoleType : byte
{
    Innocent,
    Traitor,
    Officer,
}
