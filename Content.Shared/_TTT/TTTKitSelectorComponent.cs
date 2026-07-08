// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._TTT;

/// <summary>
///     Marks the terrorist kit selection menu. The menu action is bound to this entity, so the
///     action is removed automatically once the kit is chosen and the selector is deleted.
/// </summary>
[RegisterComponent]
public sealed partial class TTTKitSelectorComponent : Component
{
}
