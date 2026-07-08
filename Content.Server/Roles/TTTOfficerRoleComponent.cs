// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;

namespace Content.Server.Roles;

/// <summary>
///     Added to mind role entities to tag that they are a TTT officer.
///     Officers count as citizens for win conditions but spawn with a fixed loadout.
/// </summary>
[RegisterComponent]
public sealed partial class TTTOfficerRoleComponent : BaseMindRoleComponent
{
}
