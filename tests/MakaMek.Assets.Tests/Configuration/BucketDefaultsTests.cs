using Shouldly;
using Sanet.MakaMek.Assets.Configuration;

namespace Sanet.MakaMek.Assets.Tests.Configuration;

/// <summary>
/// Guards the default data bucket URL against silent drift: a typo here would break asset
/// loading for every client.
/// </summary>
public class BucketDefaultsTests
{
    private const string CanonicalBucketUrl = "https://data-preview.makamek.nl";

    [Fact]
    public void BaseUrl_InBuildsWithoutAnEmbeddedUrl_FallsBackToTheCanonicalPublicOrigin()
    {
        // Tests build without -p:DataBucketBaseUrl, so the generated constant must stay null and
        // BaseUrl must resolve to the public bucket used by dev builds.
        BucketDefaults.BuildTimeBaseUrl.ShouldBeNull(
            "a non-null value means the test build embeds a release bucket URL; run tests without DataBucketBaseUrl");

        BucketDefaults.BaseUrl.ShouldBe(CanonicalBucketUrl);
    }

    [Theory]
    [InlineData("https://data-preview.makamek.nl", CanonicalBucketUrl)]
    [InlineData("  https://data-preview.makamek.nl  ", CanonicalBucketUrl)]
    [InlineData("\thttps://data-preview.makamek.nl\n", CanonicalBucketUrl)]
    [InlineData("https://new-bucket.makamek.nl", "https://new-bucket.makamek.nl")]
    public void Resolve_TrimsWhitespaceFromTheBuildTimeUrl(string buildTimeUrl, string expected)
    {
        BucketDefaults.Resolve(buildTimeUrl).ShouldBe(expected);
    }

    [Fact]
    public void Resolve_WhenNoBuildTimeUrlIsEmbedded_ReturnsTheCanonicalOrigin()
    {
        BucketDefaults.Resolve(null).ShouldBe(CanonicalBucketUrl);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\n")]
    public void Resolve_WhenTheBuildTimeUrlIsBlank_ReturnsTheCanonicalOrigin(string buildTimeUrl)
    {
        // The workflow passes the repository variable through as a literal, so an unset variable
        // can reach the build as an empty/whitespace string rather than null.
        BucketDefaults.Resolve(buildTimeUrl).ShouldBe(CanonicalBucketUrl);
    }

    [Fact]
    public void BaseUrl_IsAnAbsoluteHttpsOrigin()
    {
        var baseUrl = BucketDefaults.BaseUrl;

        baseUrl.ShouldBe(baseUrl.Trim());
        baseUrl.ShouldNotEndWith("/");

        Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri).ShouldBeTrue($"{baseUrl} must be an absolute URL");
        uri.ShouldNotBeNull();
        uri.Scheme.ShouldBe("https");
        uri.Host.ShouldBe("data-preview.makamek.nl");
    }

    [Theory]
    [InlineData("units/manifest.json")]
    [InlineData("hexes/manifest.json")]
    public void BaseUrl_ComposesManifestUrlsWithoutDoubleSlashes(string manifestPath)
    {
        // Mirrors how the stream providers compose the listing URL from the configured base URL.
        var manifestUrl = $"{BucketDefaults.BaseUrl.TrimEnd('/')}/{manifestPath}";

        manifestUrl.ShouldBe($"https://data-preview.makamek.nl/{manifestPath}");
    }
}
