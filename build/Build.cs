using NuGet.Versioning;
using Spectre.Console;

[Entry(nameof(Test))]
partial class Build : IOnStepSucceeded
{
    [Parameter]
    AbsolutePath UnityPackageFile;

    [Parameter]
    AbsolutePath ChangelogFile;

    [Parameter]
    AbsolutePath[] CheckForUnityMetaFilesIncludedDirectories = [];

    [Parameter]
    AbsolutePath[] CheckForUnityMetaFilesExcludedDirectories = [];

    readonly HashSet<string> SucceededSteps = new(StringComparer.OrdinalIgnoreCase);

    public Task OnStepSucceededAsync(string step)
    {
        SucceededSteps.Add(step);
        return Task.CompletedTask;
    }

    Step Test => _ => _
        .DependsOn(CheckForUnityMetaFiles);

    Step Publish => _ => _
        .DependsOn(Test)
        .Triggers(PublishGitHubRelease);

    Step CheckForUnityMetaFiles => _ => _
        .Executes(() =>
        {
            Log.Information("Checking if all necessary Unity .meta files exist...");

            // Verify that all files and directories have a Unity meta file (if the meta file is missing the file will be ignored when imported into Unity)
            AssertThatUnityMetaFilesExist(CheckForUnityMetaFilesIncludedDirectories, CheckForUnityMetaFilesExcludedDirectories, out int totalDirectoriesChecked, out int totalFilesChecked);

            Log.Information("Checked a total of {Directories} directories and {Files} files", totalDirectoriesChecked, totalFilesChecked);
        });

    Step UnityPackageVersionMatchesGitTagVersion => _ => _
        .OnlyWhen(GitVersionTags.CurrentCommitHasVersionTag)
        .Executes(() =>
        {
            SemanticVersion versionFromUnityPackageFile = GetVersionFromUnityPackageFile(UnityPackageFile);
            SemanticVersion versionFromGitTag = GitVersionTags.GetLatestVersionTagOnCurrentCommit();

            Assert.True(versionFromUnityPackageFile == versionFromGitTag, $"The version {versionFromUnityPackageFile} from the Unity package file does not match the version {versionFromGitTag} from the git tag!");

            Log.Information("Unity package version and git tag version match");
        });

    Step ChangelogVersionMatchesGitTagVersion => _ => _
        .OnlyWhen(GitVersionTags.CurrentCommitHasVersionTag)
        .Executes(() =>
        {
            SemanticVersion versionFromChangelog = GetLatestVersionFromChangelog(ChangelogFile);
            SemanticVersion versionFromGitTag = GitVersionTags.GetLatestVersionTagOnCurrentCommit();

            Assert.True(versionFromChangelog == versionFromGitTag, $"The version {versionFromChangelog} from the changelog does not match the version {versionFromGitTag} from the git tag!");

            Log.Information("Changelog version and git tag version match");
        });

    Step PublishGitHubRelease => _ => _
        .OnlyWhen(GitVersionTags.CurrentCommitHasVersionTag)
        .OnlyWhen(() => IsCIBuild)
        .DependsOn(UnityPackageVersionMatchesGitTagVersion)
        .DependsOn(ChangelogVersionMatchesGitTagVersion)
        .Executes(async () =>
        {
            GitHubRelease release = CreateGitHubRelease(GitVersionTags.GetLatestVersionTagOnCurrentCommit());

            Log.Information("Creating GitHub release...");

            await GitHubReleases.CreateOrUpdateAsync(release);

            Log.Information("Created GitHub release {Url}", release.Url);
        });

    Step Doctor => _ => _
        .DependsOn(CheckForUnityMetaFiles)
        .DependsOn(UnityPackageVersionMatchesGitTagVersion)
        .DependsOn(ChangelogVersionMatchesGitTagVersion)
        .Executes(() =>
        {
            bool hasVersionTag = GitVersionTags.CurrentCommitHasVersionTag();

            LogFancyStatus(SucceededSteps.Contains(nameof(CheckForUnityMetaFiles)), "Unity .meta files exist on current commit");
            LogFancyStatus(hasVersionTag, "Git version tag exists");
            LogFancyStatus(SucceededSteps.Contains(nameof(UnityPackageVersionMatchesGitTagVersion)), "Unity package version matches git tag version");
            LogFancyStatus(SucceededSteps.Contains(nameof(ChangelogVersionMatchesGitTagVersion)), "Changelog version matches git tag version");

            // Without a version tag on the current commit, preview the release for the latest version in the changelog
            SemanticVersion version = hasVersionTag ? GitVersionTags.GetLatestVersionTagOnCurrentCommit() : GetLatestVersionFromChangelog(ChangelogFile);
            GitHubRelease release = CreateGitHubRelease(version);

            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine($":notebook: GitHub Release Preview [gray](version from {(hasVersionTag ? "git tag" : "changelog")})[/]:");
            AnsiConsole.Write(new Panel(new Rows(
                    new Markup($"[bold]Tag:[/] {Markup.Escape(release.Tag)}"),
                    new Markup($"[bold]Name:[/] {Markup.Escape(release.Name ?? release.Tag)}"),
                    new Markup($"[bold]Prerelease:[/] {release.Prerelease}"),
                    new Text(""),
                    new Text(release.Notes ?? "", new Style(Color.Grey))))
                .Header(Markup.Escape(release.Name ?? release.Tag))
                .Expand());

            return;
            void LogFancyStatus(bool value, string text) => AnsiConsole.MarkupLine($"[{(value ? "green" : "red")}]{(value ? ":check_mark:" : ":multiply:")} {text}[/]");
        });

    /// <summary>
    /// Checks recursively if all files and folders have a Unity meta file.
    /// </summary>
    static void AssertThatUnityMetaFilesExist(AbsolutePath[] includeDirectories, AbsolutePath[] excludeDirectories, out int totalDirectoriesChecked, out int totalFilesChecked)
    {
        if (includeDirectories.IsNullOrEmpty() || includeDirectories.All(d => !d.DirectoryExists))
            Assert.Fail("No directories have been provided to check for .meta files or they don't exist!");

        totalDirectoriesChecked = 0;
        totalFilesChecked = 0;

        foreach (AbsolutePath includeDirectory in includeDirectories)
        {
            var directories = includeDirectory.GlobDirectories("**").Where(d => d != includeDirectory);

            foreach (AbsolutePath d in directories)
            {
                if (excludeDirectories.Contains(d))
                    continue;

                Assert.True((d.Parent! / (d.Name + ".meta")).FileExists, $"The directory '{d}' does not have a Unity meta file!");

                totalDirectoriesChecked++;
            }

            var files = includeDirectory.GlobFiles("**/*").Where(f => !f.ToString().EndsWith(".meta"));

            foreach (AbsolutePath f in files)
            {
                if (excludeDirectories.Contains(f.Parent!))
                    continue;

                Assert.True((f.Parent! / (f.Name + ".meta")).FileExists, $"The file '{f}' does not have a Unity meta file!");

                totalFilesChecked++;
            }
        }
    }

    static SemanticVersion GetVersionFromUnityPackageFile(AbsolutePath pathToUnityPackageFile)
    {
        UnityPackage? packageFile = Assert.FileExists(pathToUnityPackageFile).ReadJson<UnityPackage>();
        return SemanticVersion.Parse(Assert.NotNullOrWhiteSpace(packageFile?.Version, $"The Unity package file '{pathToUnityPackageFile}' has no version!"));
    }

    static SemanticVersion GetLatestVersionFromChangelog(AbsolutePath pathToChangelogFile)
        => SemanticVersion.Parse(GetLatestChangelogRelease(pathToChangelogFile).Version);

    static ChangelogRelease GetLatestChangelogRelease(AbsolutePath pathToChangelogFile)
        => Changelog.Read(pathToChangelogFile).LatestRelease ?? Assert.Fail<ChangelogRelease>($"The changelog '{pathToChangelogFile}' has no releases!");

    GitHubRelease CreateGitHubRelease(SemanticVersion version)
    {
        return new GitHubRelease
        {
            Tag = $"v{version}",
            Name = $"v{version}",
            Prerelease = version.IsPrerelease,
            Notes = GetLatestChangelogRelease(ChangelogFile).Notes
        };
    }

    sealed class UnityPackage
    {
        public string? Version { get; set; }
    }
}