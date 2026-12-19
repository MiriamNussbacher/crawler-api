using System.ComponentModel.DataAnnotations;
using Crawler.Dtos.Validation;

namespace Crawler.Tests.Dtos.Validation;

public class CrawlableUrlAttributeTests
{
    [Theory]
    [InlineData("https://example.com")]
    [InlineData("http://example.com/path?query=1")]
    [InlineData("https://Example.com/docs#intro")]
    [InlineData("http://8.8.8.8/")]
    [InlineData("http://172.32.0.1/")]
    [InlineData("http://[2001:4860:4860::8888]/")]
    public void IsValid_PublicHttpUrl_ReturnsSuccess(string url)
    {
        var result = Validate(url);

        Assert.Equal(ValidationResult.Success, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void IsValid_MissingValue_ReturnsSuccessSoRequiredReportsIt(string? url)
    {
        var result = Validate(url);

        Assert.Equal(ValidationResult.Success, result);
    }

    [Theory]
    [InlineData("ftp://example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("example.com")]
    [InlineData("/docs")]
    public void IsValid_NotAbsoluteHttpUrl_ReturnsError(string url)
    {
        var result = Validate(url);

        Assert.Equal("The Url field must be an absolute http or https URL.", result?.ErrorMessage);
    }

    [Theory]
    [InlineData("http://user:secret@example.com")]
    [InlineData("https://user@example.com")]
    public void IsValid_UrlWithCredentials_ReturnsError(string url)
    {
        var result = Validate(url);

        Assert.Equal("The Url field must not contain credentials.", result?.ErrorMessage);
    }

    [Theory]
    [InlineData("http://localhost:5016/api")]
    [InlineData("http://app.localhost/")]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://2130706433/")]
    [InlineData("http://0.0.0.0/")]
    [InlineData("http://10.0.0.5/")]
    [InlineData("http://100.64.0.1/")]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("http://172.16.0.1/")]
    [InlineData("http://172.31.255.255/")]
    [InlineData("http://192.168.1.1/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://[::ffff:127.0.0.1]/")]
    [InlineData("http://[fd00::1]/")]
    [InlineData("http://[fe80::1]/")]
    public void IsValid_InternalHost_ReturnsError(string url)
    {
        var result = Validate(url);

        Assert.Equal("The Url field must point to a public host.", result?.ErrorMessage);
    }

    [Fact]
    public void IsValid_NormalizedUrlLongerThanLimit_ReturnsError()
    {
        var url = "https://example.com/" + new string('é', 1000);

        var result = Validate(url);

        Assert.Equal("The Url field must be at most 2048 characters once normalized.", result?.ErrorMessage);
    }

    [Fact]
    public void IsValid_LongFragment_IsNotCountedInLength()
    {
        var url = "https://example.com/" + new string('a', 2000) + "#" + new string('b', 500);

        var result = Validate(url);

        Assert.Equal(ValidationResult.Success, result);
    }

    private static ValidationResult? Validate(string? url) =>
        new CrawlableUrlAttribute().GetValidationResult(url, new ValidationContext(new object()));
}
