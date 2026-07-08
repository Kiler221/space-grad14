// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.SetSelector;
using Content.Server.Antag;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.Roles;
using Content.Server.RoundEnd;
using Content.Server.Station.Systems;
using Content.Shared._TTT;
using Content.Shared.Examine;
using Content.Shared.GameTicking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Implants;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Robust.Shared.Containers;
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
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedSubdermalImplantSystem _implant = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly RoundEndSystem _roundEnd = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedRoleSystem _roles = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TTTRuleComponent, AfterAntagEntitySelectedEvent>(AfterAntagSelected);
        SubscribeLocalEvent<TTTTerroristRoleComponent, GetBriefingEvent>(OnGetBriefing);

        SubscribeLocalEvent<TTTPocketWatchComponent, UseInHandEvent>(OnWatchUse);
        SubscribeLocalEvent<TTTPocketWatchComponent, ExaminedEvent>(OnWatchExamined);

        SubscribeLocalEvent<TTTKitImplantComponent, OpenTTTKitEvent>(OnKitImplantOpen);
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
        var mob = args.EntityUid;

        if (!TryComp<MindContainerComponent>(mob, out var mindContainer) || mindContainer.Mind is not { } mindId)
            return;

        if (_roles.MindHasRole<TTTTerroristRoleComponent>(mindId))
        {
            ent.Comp.TotalTerrorists++;

            _antag.SendBriefing(mob, Loc.GetString("ttt-terrorist-role-greeting"), Color.Red, null);

            // The terrorist carries no physical items in hand: a concealed storage implant
            // replaces the toolbox, and a kit implant grants an action to (re)open the menu.
            _implant.AddImplant(mob, ent.Comp.ToolboxImplantProto);
            _implant.AddImplant(mob, ent.Comp.KitImplantProto);

            // The kit selector lives inside the spawn backpack so the chosen gear ends up in the
            // backpack on the terrorist's back instead of on the floor.
            var selector = Spawn(ent.Comp.KitSelectorProto, Transform(mob).Coordinates);
            if (!TryInsertIntoBackpack(mob, selector))
                _hands.TryPickupAnyHand(mob, selector);

            _ui.OpenUi(selector, SetSelectorUIKey.Key, mob);
        }
        else if (_roles.MindHasRole<TTTOfficerRoleComponent>(mindId))
        {
            _antag.SendBriefing(mob, Loc.GetString("ttt-officer-role-greeting"), Color.CornflowerBlue, null);

            // Officers get a fixed loadout: a bag prefilled with their equipment, no selection.
            var bag = Spawn(ent.Comp.OfficerBackpackProto, _transform.GetMapCoordinates(mob));
            _hands.TryPickupAnyHand(mob, bag);
        }
    }

    private void OnKitImplantOpen(Entity<TTTKitImplantComponent> ent, ref OpenTTTKitEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (TryFindKitSelector(args.Performer, out var selector))
            _ui.OpenUi(selector, SetSelectorUIKey.Key, args.Performer);
        else
            _popup.PopupEntity(Loc.GetString("ttt-kit-already-taken"), args.Performer, args.Performer);
    }

    private bool TryInsertIntoBackpack(EntityUid mob, EntityUid item)
    {
        if (_inventory.TryGetSlotEntity(mob, "back", out var backpack)
            && _container.TryGetContainer(backpack.Value, SharedSubdermalImplantSystem.BaseStorageId, out var storage))
            return _container.Insert((item, null, null, null), storage);

        return false;
    }

    private bool TryFindKitSelector(EntityUid user, out EntityUid selector)
    {
        selector = default;

        if (!_inventory.TryGetSlotEntity(user, "back", out var backpack)
            || !_container.TryGetContainer(backpack.Value, SharedSubdermalImplantSystem.BaseStorageId, out var storage))
            return false;

        foreach (var item in storage.ContainedEntities)
        {
            if (HasComp<SetSelectorComponent>(item))
            {
                selector = item;
                return true;
            }
        }

        return false;
    }

    private void OnGetBriefing(Entity<TTTTerroristRoleComponent> role, ref GetBriefingEvent args)
    {
        args.Append(Loc.GetString("ttt-terrorist-role-greeting"));
    }

    private void OnWatchUse(Entity<TTTPocketWatchComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (!TryGetTimeString(out var text))
            return;

        _popup.PopupEntity(text, ent, args.User);
        args.Handled = true;
    }

    private void OnWatchExamined(Entity<TTTPocketWatchComponent> ent, ref ExaminedEvent args)
    {
        if (TryGetTimeString(out var text))
            args.PushMarkup(text);
    }

    private bool TryGetTimeString(out string text)
    {
        text = string.Empty;

        var query = EntityQueryEnumerator<TTTRuleComponent>();
        while (query.MoveNext(out var rule))
        {
            if (rule.RoundStartTime is not { } start)
                continue;

            var remaining = rule.RoundDuration - (_timing.CurTime - start);
            if (remaining < TimeSpan.Zero)
                remaining = TimeSpan.Zero;

            text = Loc.GetString("ttt-watch-remaining", ("time", remaining.ToString(@"mm\:ss")));
            return true;
        }

        return false;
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

            if (_roles.MindHasRole<TTTTerroristRoleComponent>(mindId))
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
