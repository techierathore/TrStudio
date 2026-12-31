using System.Diagnostics;
using System.Text.RegularExpressions;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Setup;

/// <summary>
/// REQ-NFR-038, ADR-079, BRD-373 (owner, 31 Dec 2026): TrStudio can be built with the TechieRag packages made on this Mac,
/// chosen by one git-ignored switch file, so its development does not wait for GitHub. The version stands in
/// one place (Directory.Build.props); a local version can never reach git; the Mac app and its installer say
/// which TechieRag is inside; every test run leaves out the tests that make real media.
/// </summary>
public sealed class TechieRagSourceTests : IDisposable
{
    private readonly List<string> objCopies = new();

    /// <summary>Removes the throwaway folders this test made.</summary>
    public void Dispose()
    {
        foreach (var vCopy in objCopies.Where(Directory.Exists))
        {
            Directory.Delete(vCopy, true);
        }
    }

    private const string SwitchName = "techierag-local.switch";
    /// <summary>The published version, as Directory.Build.props names it; no test writes a number of its own.</summary>
    private static readonly string PublishedVersion = Regex.Match(File.ReadAllText(Path.Combine(RepoPaths.Root, "Directory.Build.props")), "<TechieRagPublishedVersion>([^<]+)</TechieRagPublishedVersion>").Groups[1].Value;

    private static string Read(params string[] aParts) => File.ReadAllText(Path.Combine(new[] { RepoPaths.Root }.Concat(aParts).ToArray()));

    [Fact(DisplayName = "REQ-NFR-038 TheTechieRagVersionStandsInOnePlace")]
    public void TheTechieRagVersionStandsInOnePlace()
    {
        var vProps = Read("Directory.Build.props");
        var vPublished = Regex.Match(vProps, "<TechieRagPublishedVersion>([^<]+)</TechieRagPublishedVersion>");
        Assert.True(vPublished.Success, "Directory.Build.props names the published TechieRag version.");
        Assert.DoesNotContain("-local", vPublished.Groups[1].Value);

        var vProjects = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.csproj", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "tests"), "*.csproj", SearchOption.AllDirectories))
            .Where(aPath => !aPath.Contains(Path.Combine("tests", ".artifacts")));
        foreach (var vProject in vProjects)
        {
            var vText = File.ReadAllText(vProject);
            Assert.False(Regex.IsMatch(vText, @"<TechieRagVersion>\s*\d"), vProject + " writes its own TechieRag version.");
            Assert.False(Regex.IsMatch(vText, "Include=\"TechieRag[^\"]*\"\\s+Version=\"\\d"), vProject + " writes a TechieRag version by hand.");
        }
    }

    [Fact(DisplayName = "REQ-NFR-038 TheMacAppTakesItsNativeFilesFromTheSameVersionAndSaysWhichIsInside")]
    public void TheMacAppTakesItsNativeFilesFromTheSameVersionAndSaysWhichIsInside()
    {
        var vApp = Read("src", "TrStudio", "TrStudio.csproj");
        Assert.Contains("techierag.media/$(TechieRagVersion.ToLowerInvariant())/runtimes/osx-arm64/native/", vApp);
        Assert.Contains("techierag-version.txt", vApp);
        // Going back from a local TechieRag to an older published one must not keep the local files inside the app.
        Assert.Contains("<Target Name=\"TechieRagFreshBundle\"", vApp);
        Assert.Contains("<RemoveDir Directories=\"$(_TechieRagBundle)\"", vApp);
        // The stamp is written only after a finished build, so a half-made app folder never passes for the new version.
        Assert.Contains("<Target Name=\"TechieRagBundledStamp\" AfterTargets=\"Build\"", vApp);

        // The stamp's path is worked out inside the build targets, where obj/ is known for each configuration and target;
        // at the top of the project it was still empty and the stamp landed in src/TrStudio/ for every build.
        var vProject = System.Xml.Linq.XDocument.Parse(vApp).Root!;
        var vTopLevel = vProject.Elements("PropertyGroup").SelectMany(aGroup => aGroup.Elements()).Select(aElement => aElement.Name.LocalName);
        Assert.DoesNotContain("_TechieRagBundledStamp", vTopLevel);
        var vStamps = vProject.Descendants("_TechieRagBundledStamp").ToList();
        Assert.NotEmpty(vStamps);
        Assert.All(vStamps, aStamp => Assert.StartsWith("$(IntermediateOutputPath)", aStamp.Value));
        Assert.All(vProject.Descendants("WriteLinesToFile"), aWrite => Assert.StartsWith("$(", aWrite.Attribute("File")!.Value));
        Assert.Contains("techierag-bundled.txt", Read(".gitignore").Split('\n').Select(aLine => aLine.Trim()));
    }

    [Fact(DisplayName = "REQ-NFR-038 TheSwitchFileIsIgnoredByGit")]
    public void TheSwitchFileIsIgnoredByGit()
    {
        var vLines = Read(".gitignore").Split('\n').Select(aLine => aLine.Trim());
        Assert.Contains("/" + SwitchName, vLines);
    }

    [Fact(DisplayName = "REQ-NFR-038 EveryTestRunLeavesOutTheTestsThatMakeRealMedia")]
    public void EveryTestRunLeavesOutTheTestsThatMakeRealMedia()
    {
        var vFilter = Regex.Match(Read("tests", "unit", "TrStudio.Tests.Unit", "TrStudio.Tests.Unit.csproj"), "<VSTestTestCaseFilter[^>]*>([^<]+)</VSTestTestCaseFilter>").Groups[1].Value;
        Assert.StartsWith("Category!=Live", vFilter);
        foreach (var vName in new[] { "AFinishedPictureWentOnlyToHuggingFace", "AFinishedTalkingShotWentOnlyToHuggingFace", "LiveOnePictureFromATestPhotoOnTheRealComfyUi", "APictureSendsOutOnlyTheModelListAsk" })
        {
            Assert.Contains("FullyQualifiedName!~" + vName, vFilter);
        }

        Assert.DoesNotContain("TheFetchGoesOnlyToHuggingFace", vFilter);
    }

    [Fact(DisplayName = "REQ-NFR-038 TheBuildTakesTheNewestLocalPackagesOnlyWhenTheSwitchIsThere")]
    public void TheBuildTakesTheNewestLocalPackagesOnlyWhenTheSwitchIsThere()
    {
        var vRoot = NewCopy();
        var vProject = Probe(vRoot);

        var vPublished = Evaluate(vProject);
        Assert.StartsWith(PublishedVersion + "|published|", vPublished);
        Assert.DoesNotContain(Path.Combine("TechieRag", "nupkg", "local"), vPublished);

        File.WriteAllText(Path.Combine(vRoot, "TrStudio", SwitchName), "local\n");
        // .10 is newer than .9; .11 is reserved with only one package and .12 with none: both are passed over.
        var vLocal = Evaluate(vProject);
        Assert.StartsWith("1.3.1-local.10|local|", vLocal);
        Assert.Contains(Path.Combine("TechieRag", "nupkg", "local"), vLocal);
    }

    [Fact(DisplayName = "REQ-NFR-038 ASwitchFileIsIgnoredOnGitHubsBuildMachines")]
    public void ASwitchFileIsIgnoredOnGitHubsBuildMachines()
    {
        var vRoot = NewCopy();
        var vProject = Probe(vRoot);
        File.WriteAllText(Path.Combine(vRoot, "TrStudio", SwitchName), "local\n");

        foreach (var vMarker in new[] { "GITHUB_ACTIONS", "CI" })
        {
            var vOnGitHub = Evaluate(vProject, new Dictionary<string, string> { [vMarker] = "true" });
            Assert.StartsWith(PublishedVersion + "|published|", vOnGitHub);
            Assert.DoesNotContain(Path.Combine("TechieRag", "nupkg", "local"), vOnGitHub);
        }
    }

    [Fact(DisplayName = "REQ-NFR-038 OneCommandPutsTheSwitchThereOrTakesItAwayAndSaysWhichTechieRagIsInUse")]
    public void OneCommandPutsTheSwitchThereOrTakesItAwayAndSaysWhichTechieRagIsInUse()
    {
        var vRoot = NewCopy();
        var vApp = Path.Combine(vRoot, "TrStudio");
        var vSwitch = Path.Combine(vApp, SwitchName);

        var vShown = Run("bash", vApp, "tools/techierag-source.sh");
        Assert.Equal(0, vShown.Code);
        Assert.Contains("TechieRag in use: " + PublishedVersion + " (published)", vShown.Output);

        var vLocal = Run("bash", vApp, "tools/techierag-source.sh", "local");
        Assert.Equal(0, vLocal.Code);
        Assert.True(File.Exists(vSwitch));
        Assert.Contains("TechieRag in use: 1.3.1-local.10 (local", vLocal.Output);

        var vBack = Run("bash", vApp, "tools/techierag-source.sh", "published");
        Assert.Equal(0, vBack.Code);
        Assert.False(File.Exists(vSwitch));
        Assert.Contains("TechieRag in use: " + PublishedVersion + " (published)", vBack.Output);
    }

    [Fact(DisplayName = "REQ-NFR-038 TheCommitCheckRefusesALocalTechieRag")]
    public void TheCommitCheckRefusesALocalTechieRag()
    {
        var vRoot = NewCopy();
        var vApp = Path.Combine(vRoot, "TrStudio");
        var vStaged = Path.Combine(vRoot, "staged");
        Directory.CreateDirectory(Path.Combine(vStaged, "src", "X"));
        var vFakeGit = Path.Combine(vRoot, "fakebin");
        Directory.CreateDirectory(vFakeGit);
        // A stand-in for git: "diff --cached --name-only" lists the staged names, "show :path" prints the staged text.
        File.WriteAllText(Path.Combine(vFakeGit, "git"),
            "#!/usr/bin/env bash\nS=\"" + vStaged + "\"\n" +
            "if [[ \"$1\" == diff ]]; then cat \"$S/.names\"; exit 0; fi\n" +
            "if [[ \"$1\" == show ]]; then cat \"$S/${2#:}\"; exit $?; fi\nexit 0\n");
        File.SetUnixFileMode(Path.Combine(vFakeGit, "git"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        void Stage(string aName, string aText)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(vStaged, aName))!);
            File.WriteAllText(Path.Combine(vStaged, aName), aText);
            File.WriteAllText(Path.Combine(vStaged, ".names"), aName + "\n");
        }

        Stage("Directory.Build.props", "<Project><PropertyGroup><TechieRagPublishedVersion>1.2.4</TechieRagPublishedVersion></PropertyGroup></Project>");
        Assert.Equal(0, Run("bash", vApp, new Dictionary<string, string> { ["PATH+"] = vFakeGit }, "tools/techierag-commit-check.sh").Code);

        Stage("Directory.Build.props", "<Project><PropertyGroup><TechieRagPublishedVersion>1.3.1-local.1</TechieRagPublishedVersion></PropertyGroup></Project>");
        var vRefused = Run("bash", vApp, new Dictionary<string, string> { ["PATH+"] = vFakeGit }, "tools/techierag-commit-check.sh");
        Assert.NotEqual(0, vRefused.Code);
        Assert.Contains("1.3.1-local.1", vRefused.Output);

        Stage("src/X/X.csproj", "<Project><ItemGroup><PackageReference Include=\"TechieRag\" Version=\"1.3.1-local.4\" /></ItemGroup></Project>");
        Assert.NotEqual(0, Run("bash", vApp, new Dictionary<string, string> { ["PATH+"] = vFakeGit }, "tools/techierag-commit-check.sh").Code);

        Stage("src/TrStudio/techierag-bundled.txt", "TechieRag 1.3.1-local.1 (local)\n");
        Assert.NotEqual(0, Run("bash", vApp, new Dictionary<string, string> { ["PATH+"] = vFakeGit }, "tools/techierag-commit-check.sh").Code);

        Stage(SwitchName, "local\n");
        Assert.NotEqual(0, Run("bash", vApp, new Dictionary<string, string> { ["PATH+"] = vFakeGit }, "tools/techierag-commit-check.sh").Code);
    }

    [Fact(DisplayName = "REQ-NFR-038 TheInstallerSaysWhichTechieRagIsInTheApp")]
    public void TheInstallerSaysWhichTechieRagIsInTheApp()
    {
        var vRoot = NewCopy();
        var vBundle = Path.Combine(vRoot, "Fake.app", "Contents", "MonoBundle");
        Directory.CreateDirectory(vBundle);
        File.WriteAllText(Path.Combine(vBundle, "techierag-version.txt"), "TechieRag 1.3.1-local.2 (local)\n");

        var vSaid = Run("bash", RepoPaths.Root, "tools/mac-install.sh", "--which-techierag", Path.Combine(vRoot, "Fake.app"));
        Assert.Equal(0, vSaid.Code);
        Assert.Contains("TechieRag in this app: 1.3.1-local.2 (local)", vSaid.Output);
        Assert.Contains("TechieRag in this app", File.ReadAllText(Path.Combine(RepoPaths.Root, "tools", "mac-install.sh")));
    }

    /// <summary>A throwaway TrStudio folder beside a fake ../TechieRag/nupkg/local holding two local versions.</summary>
    private string NewCopy()
    {
        var vRoot = Path.Combine(TestTemp.Root, "techierag-source-" + Guid.NewGuid().ToString("N")[..8]);
        objCopies.Add(vRoot);
        var vApp = Path.Combine(vRoot, "TrStudio");
        Directory.CreateDirectory(Path.Combine(vApp, "tools"));
        File.Copy(Path.Combine(RepoPaths.Root, "Directory.Build.props"), Path.Combine(vApp, "Directory.Build.props"));
        File.Copy(Path.Combine(RepoPaths.Root, "Directory.Build.targets"), Path.Combine(vApp, "Directory.Build.targets"));
        foreach (var vTool in new[] { "techierag-source.sh", "techierag-commit-check.sh" })
        {
            File.Copy(Path.Combine(RepoPaths.Root, "tools", vTool), Path.Combine(vApp, "tools", vTool));
        }

        var vFeed = Path.Combine(vRoot, "TechieRag", "nupkg", "local");
        Directory.CreateDirectory(vFeed);
        // What TechieRag leaves after four packs: .9 and .10 made whole, .11 stopped after its first package, .12 only
        // reserved. Its counter names the last reserved number, not the last made one.
        File.WriteAllText(Path.Combine(vFeed, "made-versions.txt"), "1.3.1-local.9\n1.3.1-local.10\n1.3.1-local.11\n1.3.1-local.12\n");
        File.WriteAllText(Path.Combine(vFeed, "last-local-number.txt"), "12\n");
        foreach (var vVersion in new[] { "1.3.1-local.9", "1.3.1-local.10" })
        {
            File.WriteAllText(Path.Combine(vFeed, "TechieRag." + vVersion + ".nupkg"), string.Empty);
            File.WriteAllText(Path.Combine(vFeed, "TechieRag.Media." + vVersion + ".nupkg"), string.Empty);
        }

        File.WriteAllText(Path.Combine(vFeed, "TechieRag.1.3.1-local.11.nupkg"), string.Empty);
        return vRoot;
    }

    private static string Probe(string aRoot)
    {
        var vProject = Path.Combine(aRoot, "TrStudio", "Probe.csproj");
        File.WriteAllText(vProject, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
        return vProject;
    }

    /// <summary>The TechieRag version, source and restore sources after the build has worked out which TechieRag to take.</summary>
    private static string Evaluate(string aProject, Dictionary<string, string>? aEnvironment = null)
    {
        var vResult = Run("dotnet", Path.GetDirectoryName(aProject)!, aEnvironment ?? new Dictionary<string, string>(), "msbuild", aProject, "-nologo", "-t:TechieRagResolve", "-getProperty:TechieRagVersion", "-getProperty:TechieRagSource", "-getProperty:RestoreAdditionalProjectSources");
        Assert.True(vResult.Code == 0, vResult.Output);
        string Value(string aName) => Regex.Match(vResult.Output, "\"" + aName + "\":\\s*\"([^\"]*)\"").Groups[1].Value.Replace("\\\\", "\\");
        return Value("TechieRagVersion") + "|" + Value("TechieRagSource") + "|" + Value("RestoreAdditionalProjectSources");
    }

    private static (int Code, string Output) Run(string aFile, string aDirectory, params string[] aArguments) => Run(aFile, aDirectory, new Dictionary<string, string>(), aArguments);

    private static (int Code, string Output) Run(string aFile, string aDirectory, Dictionary<string, string> aEnvironment, params string[] aArguments)
    {
        var vStart = new ProcessStartInfo(aFile) { WorkingDirectory = aDirectory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var vArgument in aArguments)
        {
            vStart.ArgumentList.Add(vArgument);
        }

        // The test host's own MSBuild settings and any CI marker would change what the child build sees.
        foreach (var vKey in vStart.Environment.Keys.Where(aKey => aKey.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase) || aKey is "CI" or "GITHUB_ACTIONS" or "VSTEST_HOST_DEBUG").ToList())
        {
            vStart.Environment.Remove(vKey);
        }

        vStart.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        foreach (var vPair in aEnvironment)
        {
            // "PATH+" puts a folder in front of the child's search path (the stand-in git); nothing is read from it here.
            vStart.Environment[vPair.Key.TrimEnd('+')] = vPair.Key.EndsWith('+') ? vPair.Value + ":" + vStart.Environment[vPair.Key.TrimEnd('+')] : vPair.Value;
        }

        using var vProcess = Process.Start(vStart)!;
        var vOut = vProcess.StandardOutput.ReadToEndAsync();
        var vErr = vProcess.StandardError.ReadToEndAsync();
        Assert.True(vProcess.WaitForExit(120_000), aFile + " did not finish in two minutes.");
        return (vProcess.ExitCode, vOut.Result + vErr.Result);
    }
}
