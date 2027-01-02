namespace TrStudioUI.Navigation;

/// <summary>
/// Factory for the two navigation surfaces of the one unified TrStudio app (ADR-012): the
/// creator studios and the (role-gated) management surface. Both are registered together and
/// <see cref="AppShellNavigation"/> picks the active one from the signed-in user's role.
/// </summary>
public static class TrStudioNavSets
{
    /// <summary>Default landing route for the creator surface (matches the login role landing).</summary>
    public const string CreatorLandingPath = "/avatar";

    /// <summary>Default landing route for the management surface (Hardware and Setup, REQ-UI-139).</summary>
    public const string ManagementLandingPath = "/admin/setup/hardware";

    /// <summary>The models of this Mac (REQ-UI-213): in the studio menu for a role that may open it, and in the management menu.</summary>
    public const string ModelsPath = "/admin/models";

    /// <summary>
    /// Builds the creator-studios navigation (Studios + Workspace groups).
    /// </summary>
    /// <returns>The creator surface navigation configuration.</returns>
    public static AppNavigationConfig CreateCreatorNavigation()
    {
        var vGroups = new List<AppNavGroup>
        {
            new("Studios", new List<AppNavItem>
            {
                new("Avatar Studio", "/avatar", "user"),
                new("Characters", "/avatar/characters", "users"),
                new("Image Studio", "/image", "image"),
                new("Video Studio", "/video", "video"),
                new("Voice Studio", "/voice", "mic"),
                new("Prompt Studio", "/prompt-studio", "message-square"),
                new("Chat", "/chat", "message-circle"),
                // BRD-259: a Lekhak episode script in, a finished video out.
                new("Episodes", "/episodes", "clapperboard"),
                new("Realistic people", "/realistic-people", "user-check"),
                new("Films", "/cartoon-reels", "film"),
                // The same page as Model Library in the management menu; AppShellNavigation leaves it out for a role that may not open it.
                new("Models", ModelsPath, "package"),
            }),
            new("Workspace", new List<AppNavItem>
            {
                new("Gallery", "/gallery", "layout-grid"),
                new("Projects", "/projects", "folder"),
                new("Library", "/library", "book-open"),
                new("Compare pictures", "/compare/pictures", "image"),
                new("Compare video", "/compare/video", "video"),
                new("Compare versions", "/compare/versions", "columns-2"),
                new("Account", "/account", "circle-user"),
            }),
        };

        return new AppNavigationConfig("TrStudio", null, vGroups);
    }

    /// <summary>
    /// Builds the management-surface navigation (Environment + Models + Governance groups)
    /// hosted under the role-gated <c>/admin/*</c> routes.
    /// </summary>
    /// <returns>The management surface navigation configuration.</returns>
    public static AppNavigationConfig CreateManagementNavigation()
    {
        var vGroups = new List<AppNavGroup>
        {
            new("Environment", new List<AppNavItem>
            {
                new("Hardware & Setup", "/admin/setup/hardware", "cpu", new[] { "/admin/setup" }),
                new("RunPod & Ops", "/admin/ops", "cloud"),
            }),
            new("Models", new List<AppNavItem>
            {
                new("Model Sources", "/admin/sources", "link"),
                new("Model Library", ModelsPath, "package"),
                new("Registry & Providers", "/admin/registry", "database"),
                new("ComfyUI Import", "/admin/comfy/import", "workflow"),
            }),
            new("Governance", new List<AppNavItem>
            {
                new("Content Policy", "/admin/policy", "shield"),
            }),
        };

        return new AppNavigationConfig("TrStudio", "admin", vGroups);
    }
}
