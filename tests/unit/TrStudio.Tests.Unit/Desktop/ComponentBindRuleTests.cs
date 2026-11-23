using System.Text.RegularExpressions;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// Owner run of 23 Nov 2026, part 4 on the real Mac app: typing <c>sd35</c> in "Find a model…" on the Venice
/// screen left all of Venice's models on view. The box was a TrBlazeUI <c>Input</c> written with
/// <c>@bind-Value:event="oninput"</c>. On a component (not an HTML element) Razor reads <c>:event</c> as the
/// name of the component's change callback, so it wired a callback called <c>oninput</c> instead of
/// <c>ValueChanged</c> and the page never heard the typing. TrBlazeUI's Input already raises ValueChanged
/// on every keystroke, so a plain <c>@bind-Value</c> is all a component needs.
/// </summary>
public class ComponentBindRuleTests
{
    [Fact(DisplayName = "REQ-UI-132 no page puts @bind-Value:event on a component (the model filter heard no typing)")]
    public void NoBindEventOnComponents()
    {
        var vRoot = Path.Combine(RepoPaths.Root, "src");
        var vSep = Path.DirectorySeparatorChar;
        // A component tag starts with a capital letter: <Input ... @bind-Value:event=...>
        var vRule = new Regex(@"<[A-Z][A-Za-z0-9.]*\b[^>]*@bind-[A-Za-z]+:event\s*=", RegexOptions.Singleline);
        var vHits = Directory.EnumerateFiles(vRoot, "*.razor", SearchOption.AllDirectories)
            .Where(aPath => !aPath.Contains($"{vSep}bin{vSep}", StringComparison.Ordinal) && !aPath.Contains($"{vSep}obj{vSep}", StringComparison.Ordinal))
            .Where(aPath => vRule.IsMatch(File.ReadAllText(aPath)))
            .Select(aPath => Path.GetRelativePath(RepoPaths.Root, aPath))
            .ToList();
        Assert.True(vHits.Count == 0, "a component with @bind-...:event (use plain @bind-Value): " + string.Join(", ", vHits));
    }

    [Fact(DisplayName = "REQ-UI-132 the provider screen's model filter is bound to the page's filter")]
    public void ModelFilterIsBound()
    {
        var vPage = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "TrStudioUI", "Pages", "Admin", "AdminProvider.razor"));
        Assert.Matches(new Regex(@"<Input @bind-Value=""objFilter""(?![^>]*:event)[^>]*data-testid=""field-model-filter"""), vPage);
    }
}
