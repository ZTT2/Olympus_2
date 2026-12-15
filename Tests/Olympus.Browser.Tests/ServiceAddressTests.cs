using Olympus.Browser.Services;

namespace Olympus.Browser.Tests;

public sealed class ServiceAddressTests
{
    [Theory]
    [InlineData("https://sync.example.com/app/", "https://sync.example.com/")]
    [InlineData("https://sync.example.com/app/messages?x=1#y", "https://sync.example.com/")]
    // A link to a real server must not be able to send the password to another one.
    [InlineData("https://sync.example.com/app/?api=https://evil.example", "https://sync.example.com/")]
    [InlineData("https://localhost.evil.example/?api=https://evil.example", "https://localhost.evil.example/")]
    [InlineData("http://127.0.0.1:5080/?api=http://127.0.0.1:5090", "http://127.0.0.1:5090/")]
    [InlineData("http://localhost:5080/?a=b&api=http%3A%2F%2Flocalhost%3A5090%2Fapp", "http://localhost:5090/")]
    [InlineData("https://localhost:8443/app/?api=https://evil.example", "https://localhost:8443/")]
    [InlineData("http://localhost:5080/?api=javascript:alert(1)", "http://localhost:5080/")]
    [InlineData("http://localhost:5090/app/", "http://localhost:5090/")]
    [InlineData(null, "http://127.0.0.1:5090/")]
    public void The_service_is_the_one_that_served_the_page_unless_the_page_is_local(string? page, string service) =>
        Assert.Equal(service, ServiceAddress.From(page).ToString());
}
