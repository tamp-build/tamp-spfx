using Tamp;
using Tamp.Sarif;
using Tamp.Spfx;
using Xunit;

namespace Tamp.Spfx.Tests;

/// <summary>
/// #9 part 1 — every adopter hand-wrote the same graph, which made the gate's position an adopter
/// decision. tamp#151 is the demonstration that the position is exactly where this goes wrong: a gate
/// upstream of evidence publication suppresses the evidence in the runs where findings exist.
/// </summary>
/// <remarks>
/// The wiring is the deliverable here, so it is asserted rather than left implicit — the same way
/// core's security pipeline pins its own staging.
/// </remarks>
public class SpfxPipelineBuildTests
{
    private sealed class TestBuild : SpfxPipelineBuild
    {
        private readonly string _web;
        private readonly SppkgPolicy? _policy;
        private readonly bool _requireNode;
        private readonly string? _versionSource;
        private readonly int? _revision;
        private readonly AbsolutePath? _previousSppkg;
        private readonly AbsolutePath? _artifactsDir;

        public TestBuild(
            string web = "web",
            SppkgPolicy? policy = null,
            bool requireNode = false,
            string? versionSource = null,
            int? revision = null,
            AbsolutePath? previousSppkg = null,
            AbsolutePath? artifactsDir = null)
        {
            _web = web;
            _policy = policy;
            _requireNode = requireNode;
            _versionSource = versionSource;
            _revision = revision;
            _previousSppkg = previousSppkg;
            _artifactsDir = artifactsDir;
        }

        protected override string SpfxWebDirectory => _web;
        protected override SppkgPolicy? SpfxDeployPolicy => _policy;
        protected override bool SpfxRequireSupportedNode => _requireNode;
        protected override string? SpfxSolutionVersionSource => _versionSource;
        protected override int SpfxSolutionVersionRevision => _revision ?? base.SpfxSolutionVersionRevision;
        protected override AbsolutePath? SpfxPreviousSppkg => _previousSppkg;
        protected override AbsolutePath SpfxArtifactsDir => _artifactsDir ?? base.SpfxArtifactsDir;

        public Target T_Preflight => SpfxPreflight;
        public Target T_Restore => SpfxRestore;
        public Target T_Stamp => SpfxStamp;
        public Target T_Test => SpfxTest;
        public Target T_Package => SpfxPackage;
        public Target T_Collect => SpfxCollect;
        public Target T_Publish => SpfxPublish;
        public Target T_Gate => SpfxGate;
        public Target T_All => SpfxAll;

        public string WebDirectory => SpfxWebDirectory;
        public bool ProductionPackage => SpfxProductionPackage;
        public bool RequireSupportedNode => SpfxRequireSupportedNode;
        public string? VersionSource => SpfxSolutionVersionSource;
        public int VersionRevision => SpfxSolutionVersionRevision;
        public AbsolutePath? PreviousSppkg => SpfxPreviousSppkg;
        public SppkgPolicy? Policy => SpfxDeployPolicy;
        public SpfxNodeSupport NodeCompatibility => SpfxNodeCompatibility;
        public AbsolutePath SarifFile => SpfxSppkgSarifFile;
        public CommandPlan RestorePlan() => SpfxRestorePlan();
    }

    private static RecordingDef Materialize(Target target)
    {
        var definition = new RecordingDef();
        target(definition);
        return definition;
    }

    // ─── the ordering, which is the whole point ───────────────────────────

    [Fact]
    public void The_Chain_Is_Preflight_Collect_Publish_Enforce()
        => Assert.Equal(
            ["SpfxPreflight", "SpfxCollect", "SpfxPublish", "SpfxGate"],
            Materialize(new TestBuild().T_All).RecordedDependencies);

    [Fact]
    public void Publication_Depends_On_The_Collect_Stage_And_The_Gate_On_Publication()
    {
        // The edge that matters: nothing between collect and publish can be made conditional on a
        // finding, and the gate cannot run before the evidence is written.
        Assert.Equal(["SpfxCollect"], Materialize(new TestBuild().T_Publish).RecordedDependencies);
        Assert.Equal(["SpfxPublish"], Materialize(new TestBuild().T_Gate).RecordedDependencies);
    }

    [Fact]
    public void Preflight_Runs_Before_Anything_Builds()
    {
        // The Node check's only value is replacing a confusing failure inside Heft with a named one,
        // which requires it to run first. Restore and stamp both wait for it.
        Assert.Equal(["SpfxPreflight"], Materialize(new TestBuild().T_Restore).RecordedDependencies);
        Assert.Equal(["SpfxPreflight"], Materialize(new TestBuild().T_Stamp).RecordedDependencies);
        Assert.Empty(Materialize(new TestBuild().T_Preflight).RecordedDependencies);
    }

    [Fact]
    public void Test_Waits_For_Restore_And_Stamp_And_Package_For_Test()
    {
        // heft package-solution does not rebuild, so packaging before a successful test would ship
        // stale bundles.
        Assert.Equal(["SpfxRestore", "SpfxStamp"], Materialize(new TestBuild().T_Test).RecordedDependencies);
        Assert.Equal(["SpfxTest"], Materialize(new TestBuild().T_Package).RecordedDependencies);
        Assert.Equal(["SpfxPackage"], Materialize(new TestBuild().T_Collect).RecordedDependencies);
    }

    [Fact]
    public void Every_Stage_From_Collect_Onward_Survives_An_Upstream_Failure()
    {
        // Without this, a failed test suppresses the .sppkg inspection and its SARIF — losing the
        // evidence on exactly the runs that needed it. This is the property, so it is asserted.
        var build = new TestBuild();
        foreach (var (name, target) in new (string, Target)[]
        {
            ("SpfxRestore", build.T_Restore),
            ("SpfxStamp", build.T_Stamp),
            ("SpfxTest", build.T_Test),
            ("SpfxPackage", build.T_Package),
            ("SpfxCollect", build.T_Collect),
            ("SpfxPublish", build.T_Publish),
            ("SpfxGate", build.T_Gate),
        })
        {
            Assert.True(Materialize(target).RecordedAssuredAfterFailure,
                $"{name} must be assured-after-failure so evidence survives an upstream failure");
        }
    }

    [Fact]
    public void Every_Target_Has_A_Description()
    {
        var build = new TestBuild();
        foreach (var target in new[]
        {
            build.T_Preflight, build.T_Restore, build.T_Stamp, build.T_Test,
            build.T_Package, build.T_Collect, build.T_Publish, build.T_Gate, build.T_All,
        })
        {
            Assert.False(string.IsNullOrWhiteSpace(Materialize(target).RecordedDescription));
        }
    }

    // ─── the seams ────────────────────────────────────────────────────────

    [Fact]
    public void Policy_And_Version_Source_Default_To_Nothing()
    {
        // Both belong to the adopter. Inventing a version would make the shipped version a surprise,
        // and inventing a policy would enforce an opinion core deliberately does not hold.
        var build = new TestBuild();

        Assert.Null(build.Policy);
        Assert.Null(build.VersionSource);
        Assert.Null(build.PreviousSppkg);
        Assert.Equal(0, build.VersionRevision);
    }

    [Fact]
    public void An_Unsupported_Node_Warns_Rather_Than_Fails_By_Default()
    {
        // An unsupported-but-working pair is a real situation during an upgrade, and a hard failure
        // on a newly released Node major would break builds that are fine.
        Assert.False(new TestBuild().RequireSupportedNode);
    }

    [Fact]
    public void Packaging_Is_Production_By_Default()
        => Assert.True(new TestBuild().ProductionPackage);

    // ─── #29: the restore starts an npm that exists ───────────────────────

    /// <summary>A PATH lookup that answers from a fixed list and finds nothing else.</summary>
    private static Func<string, string?> Lookup(params (string Name, string Path)[] files)
        => name => files.Where(f => f.Name == name).Select(f => f.Path).FirstOrDefault();

    [NpmFact]
    public void The_Restore_Plan_Is_Npm_Ci_In_The_Web_Directory()
    {
        var plan = new TestBuild("my-web").RestorePlan();

        // An absolute path to a file that is there: core starts it as it stands, with no lookup.
        Assert.True(Path.IsPathFullyQualified(plan.Executable), plan.Executable);
        Assert.True(File.Exists(plan.Executable), plan.Executable);
        Assert.Equal("npm", Path.GetFileNameWithoutExtension(plan.Executable), ignoreCase: true);
        if (OperatingSystem.IsWindows())
            Assert.Contains(Path.GetExtension(plan.Executable).ToLowerInvariant(), new[] { ".cmd", ".exe", ".bat" });

        Assert.Equal(["ci"], plan.Arguments);
        Assert.Equal("my-web", plan.WorkingDirectory);
    }

    [Theory]
    [InlineData(@"C:\node\npm.cmd")]
    [InlineData(@"C:\node\npm.CMD")]
    [InlineData(@"C:\Program Files\Volta\npm.exe")]
    public void On_Windows_The_Npm_Found_On_Path_Is_Used(string npm)
        => Assert.Equal(npm, SpfxPipelineBuild.ResolveNpm(Lookup(("npm", npm)), isWindows: true));

    [Theory]
    [InlineData(@"C:\scripts\npm")]
    [InlineData(@"C:\scripts\npm.ps1")]
    public void On_Windows_A_Script_That_Cannot_Be_Started_Is_Passed_Over(string script)
    {
        Assert.Equal(@"C:\node\npm.cmd", SpfxPipelineBuild.ResolveNpm(
            Lookup(("npm", script), ("npm.cmd", @"C:\node\npm.cmd")), isWindows: true));
        Assert.Equal(@"C:\volta\npm.exe", SpfxPipelineBuild.ResolveNpm(
            Lookup(("npm", script), ("npm.exe", @"C:\volta\npm.exe")), isWindows: true));

        var ex = Assert.Throws<InvalidOperationException>(
            () => SpfxPipelineBuild.ResolveNpm(Lookup(("npm", script)), isWindows: true));
        Assert.Contains("npm was not found on PATH", ex.Message);
    }

    [Fact]
    public void Elsewhere_The_Extensionless_Npm_Is_Used()
        => Assert.Equal("/usr/local/bin/npm",
            SpfxPipelineBuild.ResolveNpm(Lookup(("npm", "/usr/local/bin/npm")), isWindows: false));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_Missing_Npm_Is_Named_With_The_Method_To_Override(bool isWindows)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => SpfxPipelineBuild.ResolveNpm(Lookup(), isWindows));

        Assert.Contains("npm was not found on PATH", ex.Message);
        Assert.Contains("SpfxRestorePlan()", ex.Message);
    }

    /// <summary>
    /// The default restore stage, started the way core's executor starts it, on a project with no
    /// dependencies: nothing is downloaded, and no SPFx package is involved.
    /// </summary>
    [NpmFact]
    public async Task The_Default_Restore_Stage_Runs_Npm_Ci()
    {
        using var project = new TempDir();
        File.WriteAllText(project.File("package.json"),
            """{ "name": "throwaway", "version": "1.0.0", "private": true }""");
        File.WriteAllText(project.File("package-lock.json"),
            """{ "name": "throwaway", "version": "1.0.0", "lockfileVersion": 3, "requires": true, "packages": { "": { "name": "throwaway", "version": "1.0.0" } } }""");
        // `npm ci` starts by removing an existing node_modules, so this file shows whether it ran.
        Directory.CreateDirectory(project.File("node_modules/leftover"));
        File.WriteAllText(project.File("node_modules/leftover/index.js"), "");

        var plan = Assert.Single(Materialize(new TestBuild(project.Path).T_Restore).RunExecutes());
        var output = TextWriter.Synchronized(new StringWriter());
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        // The limit is a hang guard only.
        var exit = await Task.Run(() => ProcessRunner.Execute(plan, output, output)).WaitAsync(TimeSpan.FromSeconds(180));

        var report = $"{plan.Executable} ci: exit {exit} after {elapsed.Elapsed}, output:{Environment.NewLine}{output}";
        Assert.True(exit == 0, report);
        Assert.False(File.Exists(project.File("node_modules/leftover/index.js")), report);
    }

    [Fact]
    public void The_Bundled_Node_Data_Is_The_Default()
        => Assert.Same(SpfxNodeSupport.Bundled, new TestBuild().NodeCompatibility);

    [Fact]
    public void The_Sarif_Lands_Under_The_Artifacts_Directory()
        => Assert.EndsWith(Path.Combine("artifacts", "spfx", "sppkg.sarif"), new TestBuild().SarifFile.Value, StringComparison.Ordinal);

    // ─── #14: the version source accepts what a build actually has ───────

    private static string StampedVersion(string versionSource, int? revision = null)
    {
        using var project = Fixture.CopyProject();
        var build = new TestBuild(project.Path, versionSource: versionSource, revision: revision);

        Materialize(build.T_Stamp).RunExecutes();

        return SpfxProject.Load(project.Path).Solution.Version!;
    }

    [Fact]
    public void A_Semantic_Version_Source_Is_Stamped_With_Revision_Zero_By_Default()
    {
        // The README's example: a [Parameter] Version from a tag or GitVersion is three-part, and
        // used to throw FormatException on the first run.
        Assert.Equal("1.4.2.0", StampedVersion("1.4.2"));
    }

    [Fact]
    public void A_Semantic_Version_Source_Takes_Its_Revision_From_The_Seam()
    {
        Assert.Equal("1.4.2.17", StampedVersion("1.4.2", revision: 17));

        // Pre-release and build metadata have nowhere to go in a solution version; the revision is
        // what keeps two pre-releases of the same core version in order.
        Assert.Equal("2.0.0.5", StampedVersion("v2.0.0-rc.1+abc123", revision: 5));
    }

    [Fact]
    public void A_Four_Part_Version_Source_Is_Stamped_As_Is()
    {
        // Already a solution version: the revision seam does not touch it.
        Assert.Equal("3.1.4.15", StampedVersion("3.1.4.15", revision: 99));
    }

    [Theory]
    [InlineData("1.4")]
    [InlineData("1.4.2.0.1")]
    [InlineData("latest")]
    [InlineData("1.4.x")]
    public void A_Version_Source_That_Is_Neither_Form_Fails_And_Names_Both(string source)
    {
        var ex = Assert.Throws<FormatException>(() => StampedVersion(source));

        Assert.Contains($"'{source}'", ex.Message);
        Assert.Contains("SharePoint solution version", ex.Message);
        Assert.Contains("semantic version", ex.Message);
    }

    [Fact]
    public void No_Version_Source_Leaves_The_Committed_Version()
    {
        using var project = Fixture.CopyProject();

        Materialize(new TestBuild(project.Path).T_Stamp).RunExecutes();

        Assert.Equal("1.2.3.4", SpfxProject.Load(project.Path).Solution.Version);
    }

    // ─── #15: the drift rules need the deployed release ──────────────────

    /// <summary>
    /// A copy of the probe project with the probe <c>.sppkg</c> where packaging would have written it,
    /// so <see cref="SpfxPipelineBuild.SpfxPublish"/> runs without Node or Heft.
    /// </summary>
    private static TempDir PackagedProject()
    {
        var project = Fixture.CopyProject();
        var sppkg = SpfxProject.Load(project.Path).Outputs.Sppkg;
        Directory.CreateDirectory(Path.GetDirectoryName(sppkg)!);
        File.Copy(Fixture.Sppkg, sppkg);
        return project;
    }

    /// <summary>A deployed release that requested no API permissions, at a lower version than the probe.</summary>
    private static string WritePreviousSppkg(TempDir dir)
    {
        var path = dir.File("previous.sppkg");
        using var zip = Fixture.Zip(("AppManifest.xml", Fixture.AppManifest(version: "1.0.0.0", skipFeatureDeployment: true)));
        File.WriteAllBytes(path, zip.ToArray());
        return path;
    }

    private static List<string> PublishedRuleIds(TestBuild build, AbsolutePath artifacts)
    {
        Materialize(build.T_Publish).RunExecutes();
        var sarif = SarifReader.Parse(File.ReadAllText((artifacts / "sppkg.sarif").Value));
        return sarif.Runs[0].Results!.Select(r => r.RuleId!).ToList();
    }

    [Fact]
    public void With_A_Previous_Package_A_New_Permission_Is_Reported()
    {
        using var project = PackagedProject();
        var previous = WritePreviousSppkg(project);
        var artifacts = AbsolutePath.Create(project.File("artifacts"));

        var rules = PublishedRuleIds(new TestBuild(project.Path, previousSppkg: AbsolutePath.Create(previous), artifactsDir: artifacts), artifacts);

        // The probe requests Microsoft Graph and Contoso API; the deployed release requested neither.
        Assert.Equal(2, rules.Count(r => r == SppkgRules.NewPermission));
        Assert.DoesNotContain(SppkgRules.VersionNotIncreased, rules);   // 1.2.3.4 > 1.0.0.0
    }

    [Fact]
    public void With_A_Previous_Package_The_Gate_Can_Fail_On_Drift()
    {
        // The point of supplying it: a policy that requires a human for new permissions now has
        // something to compare against, inside the pipeline rather than only by hand.
        using var project = PackagedProject();
        var previous = WritePreviousSppkg(project);
        var policy = new SppkgPolicy
        {
            AllowAnyPermission = true,
            AllowCustomScript = true,
            AllowedScriptHosts = ["code.jquery.com"],
            NewPermissionSeverity = SppkgSeverity.Error,
        };
        var build = new TestBuild(project.Path, policy: policy,
            previousSppkg: AbsolutePath.Create(previous), artifactsDir: AbsolutePath.Create(project.File("artifacts")));

        Materialize(build.T_Publish).RunExecutes();
        var ex = Assert.Throws<SppkgPolicyException>(() => Materialize(build.T_Gate).RunExecutes());

        Assert.Equal([SppkgRules.NewPermission, SppkgRules.NewPermission], ex.Result.Errors.Select(f => f.RuleId));
    }

    [Fact]
    public void Without_A_Previous_Package_No_Drift_Rule_Fires()
    {
        using var project = PackagedProject();
        var artifacts = AbsolutePath.Create(project.File("artifacts"));

        var rules = PublishedRuleIds(new TestBuild(project.Path, artifactsDir: artifacts), artifacts);

        // Unchanged behaviour: the same findings as evaluating the probe on its own.
        Assert.Equal(
            new SppkgPolicy().Evaluate(SppkgInspector.Inspect(Fixture.Sppkg)).Findings.Select(f => f.RuleId).OrderBy(x => x, StringComparer.Ordinal),
            rules.OrderBy(x => x, StringComparer.Ordinal));
        Assert.DoesNotContain(rules, r => r.StartsWith("SPFX02", StringComparison.Ordinal));
    }

    [Fact]
    public void A_Configured_But_Missing_Previous_Package_Is_Not_A_Failure()
    {
        // A first release has no previous package. The run carries on without the comparison.
        using var project = PackagedProject();
        var artifacts = AbsolutePath.Create(project.File("artifacts"));
        var missing = AbsolutePath.Create(project.File("not-deployed-yet.sppkg"));

        var rules = PublishedRuleIds(new TestBuild(project.Path, previousSppkg: missing, artifactsDir: artifacts), artifacts);

        Assert.DoesNotContain(rules, r => r.StartsWith("SPFX02", StringComparison.Ordinal));
    }
}
