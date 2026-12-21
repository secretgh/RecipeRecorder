using RecipeRecorder.Application;

namespace RecipeRecorder.Application.Tests;

public class ApiUrlTests
{
    [Theory]
    [InlineData("https://localhost:7187", "https://localhost:7187/")]
    [InlineData("https://localhost:7187/", "https://localhost:7187/")]
    [InlineData("  http://10.0.2.2:5135  ", "http://10.0.2.2:5135/")]
    [InlineData("https://abc123-5135.euw.devtunnels.ms", "https://abc123-5135.euw.devtunnels.ms/")]
    [InlineData("https://host.example/api?x=1#frag", "https://host.example/api/")]
    public void TryNormalize_AcceptsHttpAndHttps_AndAddsTrailingSlash(string input, string expected)
    {
        var ok = ApiUrl.TryNormalize(input, out var normalized, out var error);

        Assert.True(ok);
        Assert.Equal(expected, normalized);
        Assert.Null(error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("localhost:7187")]
    [InlineData("ftp://example.com/")]
    [InlineData("not a url")]
    public void TryNormalize_RejectsMissingOrNonHttpUrls(string? input)
    {
        var ok = ApiUrl.TryNormalize(input, out var normalized, out var error);

        Assert.False(ok);
        Assert.Equal(string.Empty, normalized);
        Assert.False(string.IsNullOrEmpty(error));
    }
}
