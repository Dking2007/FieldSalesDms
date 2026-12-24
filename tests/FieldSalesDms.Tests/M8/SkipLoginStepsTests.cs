using FieldSalesDms.Web.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace FieldSalesDms.Tests.M8;

public class SkipLoginStepsTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData("Development", "true", true)]
    [InlineData("Development", null, false)]
    [InlineData("Staging", "true", false)]
    [InlineData("Production", "true", false)]
    public void BR205_login_steps_can_be_skipped_only_in_development(string env, string? value, bool skipped)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:SkipLoginSteps"] = value }).Build();
        Assert.Equal(skipped, TwoFactorService.SkipLoginSteps(new Env(env), config));
    }
}
