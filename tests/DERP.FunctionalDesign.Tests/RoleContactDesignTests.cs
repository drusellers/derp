using DERP.Abstractions;
using static DERP.FunctionalDesign.Tests.DesignDocumentTests;

namespace DERP.FunctionalDesign.Tests;

public sealed class RoleContactDesignTests
{
    private static readonly DesignDefinition Definition = DesignCatalog.Get("erp-roles-and-contacts", 1);
    private static DesignSession Interview()
    {
        var session = new DesignSession(Guid.NewGuid(), "Business owners", Definition, "");
        session.ReplaceAnswers(ErpRoles.BusinessOwners.SelectMany(r => new[] {
            Answer(r.Id + "-name", "Alex Owner"),
            Answer(r.Id + "-email", "alex@example.com")
        }).Select(a => DesignDocuments.Normalize(Definition, a)).ToArray());
        return session;
    }
    private static DesignPlan Plan(DesignSession session) =>
        DesignBindings.Plan(session, Definition, new("test", [], [], []), DateTimeOffset.UnixEpoch);

    [Test]
    public void Every_role_has_a_name_email_color_and_duotone_icon()
    {
        Assert.That(Definition.Questions.Count, Is.EqualTo(ErpRoles.BusinessOwners.Count * 2));
        Assert.That(ErpRoles.All.Select(r => r.Id).Distinct().Count(), Is.EqualTo(ErpRoles.All.Count));
        Assert.That(ErpRoles.All.Select(r => r.Color).Distinct().Count(), Is.EqualTo(ErpRoles.All.Count));
        Assert.That(ErpRoles.All.All(r => r.Icon.StartsWith("fa-")), Is.True);
        var session = Interview();
        var plan = Plan(session);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes, Is.Empty);
        Assert.That(DesignBindings.ConfigurationKeysFor(Definition), Is.Empty);
        var exported = DesignDocuments.ReadAnswers(DesignDocuments.Export(session));
        Assert.That(exported.Answers.OrderBy(a => a.QuestionId).Select(a => a.Value.GetString()), Is.EqualTo(session.Answers().OrderBy(a => a.QuestionId).Select(a => a.Value.GetString())));
    }

    [TestCase("not-an-email")]
    [TestCase("Alex <alex@example.com>")]
    [TestCase("a@example.com,b@example.com")]
    [TestCase("a@localhost")]
    public void Invalid_contact_email_blocks_reviewed_application(string email)
    {
        var session = Interview();
        session.ReplaceAnswers(session.Answers().Where(a => a.QuestionId != "sales-email").Append(Answer("sales-email", email)).ToArray());
        Assert.That(Plan(session).CanApply, Is.False);
    }

    [Test]
    public void Missing_contacts_block_and_changing_a_contact_invalidates_the_fingerprint()
    {
        var empty = new DesignSession(Guid.NewGuid(), "No owners", Definition, "");
        Assert.That(Plan(empty).CanApply, Is.False);
        var session = Interview();
        var before = Plan(session);
        session.ReplaceAnswers(session.Answers().Where(a => a.QuestionId != "sales-name").Append(Answer("sales-name", "New Owner")).ToArray());
        Assert.That(Plan(session).Fingerprint, Is.Not.EqualTo(before.Fingerprint));
    }
}
