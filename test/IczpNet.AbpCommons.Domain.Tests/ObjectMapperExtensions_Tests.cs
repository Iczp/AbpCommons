using IczpNet.AbpCommons.Extensions;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Reflection;
using Volo.Abp.ObjectMapping;
using Xunit;

namespace IczpNet.AbpCommons;

public class ObjectMapperExtensions_Tests
{
    [Fact]
    public void RuntimeTypesAreDispatchedThroughAbpObjectMapper()
    {
        var services = new ServiceCollection();
        services.AddSingleton(DispatchProxy.Create<IObjectMapper, TestObjectMapperProxy>());
        using var provider = services.BuildServiceProvider();
        provider.UseStaticObjectMapper();

        var mapped = new Source("content").MapTo(typeof(Source), typeof(Destination));

        Xunit.Assert.Equal("content", Xunit.Assert.IsType<Destination>(mapped).Value);
    }

    public record Source(string Value);

    public class Destination
    {
        public string Value { get; set; }
    }

    public class TestObjectMapperProxy : DispatchProxy
    {
        protected override object Invoke(MethodInfo method, object[] args)
        {
            Xunit.Assert.Equal(nameof(IObjectMapper.Map), method.Name);
            Xunit.Assert.Equal([typeof(Source), typeof(Destination)], method.GetGenericArguments());
            return new Destination { Value = Xunit.Assert.IsType<Source>(args[0]).Value };
        }
    }
}
