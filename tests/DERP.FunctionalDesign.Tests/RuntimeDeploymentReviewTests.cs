using Microsoft.EntityFrameworkCore;

namespace DERP.FunctionalDesign.Tests;

public sealed partial class FunctionalDesignOperationsTests
{
    [Test]
    public async Task Runtime_deployment_review_preserves_v1_and_records_only_explicitly_reviewed_decisions()
    {
        var legacy=DesignCatalog.Get("event-management",1);
        var definition=DesignCatalog.Get("event-management",2);
        Assert.That(legacy.Questions.Any(q=>q.Binding=="event-worker-hosting"),Is.True);
        Assert.That(definition.Questions.All(q=>q.Binding=="review-note" && q.Kind=="essay"),Is.True);
        Assert.That(DesignBindings.ConfigurationKeysFor(definition),Is.Empty);
        var created=await Service().Create(new(Guid.NewGuid(),Guid.NewGuid(),"Runtime deployment review","event-management",2,"Development"));
        var answers=definition.Questions.Select(q=>DesignDocumentTests.Answer(q.Id,"Operator review recorded; verify deployment evidence externally.",reviewed:true,notes:"Operator verified external deployment evidence; no automatic configuration changes.")).ToArray();
        await Service().SaveAnswers(created.SessionId,new(Guid.NewGuid(),created.Version,answers));
        var plan=await Service().Preview(created.SessionId);
        Assert.That(plan.CanApply,Is.True);
        Assert.That(plan.Changes,Is.Empty);
        await Service().Apply(created.SessionId,ApplyRequest(plan));
        Assert.That(await Config.ConfigurationEntries.CountAsync(),Is.Zero,"Questionnaire evidence must not grant/start workers or write secrets.");
        var exported=DesignDocuments.ReadAnswers(await Service().Export(created.SessionId));
        Assert.That(exported.Header.DefinitionVersion,Is.EqualTo(2));
    }
}
