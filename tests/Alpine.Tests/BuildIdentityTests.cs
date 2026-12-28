using System.Reflection;
using Alpine.Core;
using Alpine.Runtime;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace Alpine.Tests;

[TestClass]
public sealed class BuildIdentityTests
{
    [TestMethod]
    public void RuntimeReportsCoreAssemblyInformationalVersion()
    {
        var metadata = typeof(BuildIdentity).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>();

        Assert.IsNotNull(metadata);
        Assert.IsFalse(string.IsNullOrWhiteSpace(metadata.InformationalVersion));
        Assert.AreEqual(metadata.InformationalVersion, BuildIdentity.InformationalVersion);
        Assert.AreEqual(BuildIdentity.InformationalVersion, RuntimeInfo.InformationalVersion);
    }
}
