using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace FieldSalesDms.Tests.Demo;

public class PublicDemoTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "x";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IConfiguration Config(bool on) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Demo:Public"] = on ? "true" : "false" }).Build();

    [Theory]
    [InlineData("Staging", true, true)]
    [InlineData("Staging", false, false)]
    [InlineData("Production", true, false)]
    [InlineData("Development", true, false)]
    public void Only_staging_with_flag_is_public_demo(string env, bool flag, bool expected) =>
        Assert.Equal(expected, PublicDemo.On(new Env(env), Config(flag)));

    [Theory]
    [InlineData("POST", "/account/change-password", true)]
    [InlineData("POST", "/account/two-factor/setup", true)]
    [InlineData("POST", "/admin/users/7d3f0a8e-0000-0000-0000-000000000000", true)]
    [InlineData("POST", "/admin/roles", true)]
    [InlineData("GET", "/admin/users", false)]
    [InlineData("POST", "/field/phieu-don/12", false)]
    [InlineData("POST", "/account/login", false)]
    public void Account_changes_are_locked_but_normal_work_is_not(string method, string path, bool locked)
    {
        var ctx = new DefaultHttpContext();
        (ctx.Request.Method, ctx.Request.Path) = (method, path);
        Assert.Equal(locked, PublicDemo.IsLocked(ctx.Request));
    }
}
