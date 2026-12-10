using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Pages.ScreenLayouts;

namespace DERP.Web.Pages.ScreenLayouts;

[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class EditModel(RecordScreenRegistry screens, RecordIdentityReader identities, ScreenLayoutStore layouts, WidgetRegistry registry,
    IOperationAuthorizer authorizer, IUiFeatureAvailability features)
    : EntityLayoutPageModel(screens, identities, layouts, registry, authorizer, features);
