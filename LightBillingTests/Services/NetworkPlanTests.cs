using System;
using System.Linq;
using Domain.Client;
using LightBilling.NetworkSync;
using NUnit.Framework;

namespace LightBillingTests.Services;

public class NetworkPlanTests
{
    private static NetworkRule[] Plan(Client c, int? speed = 10, string white = "192.0.2.1") =>
        NetworkPlan.Rules(c, "10.0.0.2", white, speed).ToArray();

    [Test]
    public void ChangesAreScopedToAffectedRules()
    {
        var client = new Client { Id = 42, IsActive = true };
        var original = Plan(client);
        Assert.That(original, Has.Length.EqualTo(3));
        client.Comment = "unrelated";
        Assert.That(NetworkPlan.Compare(original, Plan(client)), Is.Empty);
        Assert.That(NetworkPlan.Compare(original, Plan(client, 20)),
            Is.EqualTo(new[] { new RuleChange(42, "shaper", "update") }));
        Assert.That(NetworkPlan.Compare(original, Plan(client, white: "192.0.2.2")).Select(x => x.Rule),
            Is.EquivalentTo(new[] { "srcnat", "dstnat" }));
        Assert.That(Plan(client, null).Single(x => x.Kind == "shaper").LimitBps, Is.EqualTo(1000000));
        Assert.That(Plan(client, white: null), Is.Empty);
    }

    [Test]
    public void CreditAndActivationControlAllThreeRules()
    {
        var client = new Client { Id = 42, IsActive = true, Balance = -1, Credit = 2,
            CreditValidFrom = DateTime.Now.AddHours(-2), CreditValidTo = DateTime.Now.AddHours(1) };
        var active = Plan(client);
        Assert.That(active, Has.Length.EqualTo(3));
        client.CreditValidTo = DateTime.Now.AddHours(-1);
        Assert.That(Plan(client), Is.Empty);
        Assert.That(NetworkPlan.Compare(active, Plan(client)).Select(x => x.Operation),
            Is.EqualTo(new[] { "remove", "remove", "remove" }));
        client.Balance = 0;
        Assert.That(Plan(client), Is.EqualTo(active));
        client.IsActive = false;
        Assert.That(Plan(client), Is.Empty);
        client.IsActive = true;
        client.IsDeleted = true;
        Assert.That(Plan(client), Is.Empty);
    }
}
