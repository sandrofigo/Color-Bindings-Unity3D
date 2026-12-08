// #define MOCK_GIT_TAG

using NuGet.Versioning;

static class GitVersionTags
{
    public static bool CurrentCommitHasVersionTag()
    {
#if MOCK_GIT_TAG
        return true;
#endif

        return GetVersionTagsOnCurrentCommit().Any();
    }

    public static SemanticVersion GetLatestVersionTagOnCurrentCommit()
    {
#if MOCK_GIT_TAG
        return new SemanticVersion(1, 0, 0);
#endif

        return GetVersionTagsOnCurrentCommit().OrderByDescending(v => v).FirstOrDefault() ?? new SemanticVersion(0, 0, 0);
    }

    static IEnumerable<SemanticVersion> GetVersionTagsOnCurrentCommit()
        => GitRepository.Current.GetCurrentTags()
            .Select(t => SemanticVersion.TryParse(t.TrimStart('v'), out SemanticVersion? v) ? v : null)
            .OfType<SemanticVersion>();
}
