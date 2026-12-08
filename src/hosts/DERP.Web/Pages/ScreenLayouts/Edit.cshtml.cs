using DERP.Abstractions;
using DERP.UI;
using DERP.Web.UiComposition;
using DERP.Web.Pages.ScreenLayouts;

namespace DERP.Web.Pages.ScreenLayouts;

[DERP.Web.UiComposition.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class EditModel(RecordScreenCatalog screens, RecordIdentityReader identities, ScreenLayoutStore layouts, WidgetRegistry registry,
    IOperationAuthorizer authorizer, IUiFeatureAvailability features)
    : EntityLayoutPageModel(screens, identities, layouts, registry, authorizer, features);
