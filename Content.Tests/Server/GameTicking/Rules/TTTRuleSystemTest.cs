using Content.Server.GameTicking.Rules;
using Content.Server.GameTicking.Rules.Components;
using NUnit.Framework;

namespace Content.Tests.Server.GameTicking.Rules;

[TestFixture]
public sealed class TTTRuleSystemTest
{
    [Test]
    public void TraitorsWinWhenAllInnocentsAreDead()
    {
        var roles = new[]
        {
            TTTRoleType.Traitor,
            TTTRoleType.Traitor,
        };

        var outcome = TTTRuleSystem.EvaluateRoundOutcome(roles);

        Assert.That(outcome, Is.EqualTo(TTTRoleType.Traitor));
    }

    [Test]
    public void InnocentsWinWhenAllTraitorsAreDead()
    {
        var roles = new[]
        {
            TTTRoleType.Innocent,
            TTTRoleType.Innocent,
            TTTRoleType.Officer,
        };

        var outcome = TTTRuleSystem.EvaluateRoundOutcome(roles);

        Assert.That(outcome, Is.EqualTo(TTTRoleType.Innocent));
    }

    [Test]
    public void NoWinnerWhileBothSidesHaveAlivePlayers()
    {
        var roles = new[]
        {
            TTTRoleType.Traitor,
            TTTRoleType.Innocent,
            TTTRoleType.Officer,
        };

        var outcome = TTTRuleSystem.EvaluateRoundOutcome(roles);

        Assert.That(outcome, Is.Null);
    }
}
