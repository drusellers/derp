using DERP.Abstractions;
using DERP.UI;
using DERP.Web.UiComposition;
using DERP.Web.Pages.ScreenLayouts;

namespace DERP.Web.Pages.MasterData.Customers;

[DERP.Web.UiComposition.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class LayoutModel(RecordScreenCatalog screens, RecordIdentityReader identities, ScreenLayoutStore layouts, WidgetRegistry registry,
    IOperationAuthorizer authorizer, IUiFeatureAvailability features)
    : EntityLayoutPageModel(screens, identities, layouts, registry, authorizer, features)
{
    protected override string RequestedScreenKey => ScreenKeys.CustomerDetail;
}
