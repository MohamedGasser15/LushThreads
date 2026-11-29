using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Domain.Entites;
using LushThreads.Infrastructure.Data;
using LushThreads.Infrastructure.Persistence;
using LushThreads.Infrastructure.Services;
using LushThreads.Web.Areas.Customer.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.Reflection;
using System.Xml.Linq;

namespace LushThreads.Tests
{
    /// <summary>
    /// Verifies Clean Architecture dependency rules at both the .csproj and compiled-assembly levels.
    /// </summary>
    public class ArchitectureTests
    {
        private static string SolutionRoot
        {
            get
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null && !File.Exists(Path.Combine(dir.FullName, "LushThreads.sln")))
                    dir = dir.Parent;
                Assert.NotNull(dir);
                return dir!.FullName;
            }
        }

        [Fact]
        public void DomainCsproj_HasNoForbiddenFrameworkOrLayerDependencies()
        {
            var doc = XDocument.Load(Path.Combine(SolutionRoot, "LushThreads.Domain", "LushThreads.Domain.csproj"));
            var frameworkRefs = doc.Descendants("FrameworkReference").Select(x => x.Attribute("Include")?.Value).ToList();
            var projectRefs = doc.Descendants("ProjectReference").Select(x => x.Attribute("Include")?.Value).ToList();
            var packageRefs = doc.Descendants("PackageReference").Select(x => x.Attribute("Include")?.Value).ToList();

            Assert.DoesNotContain("Microsoft.AspNetCore.App", frameworkRefs);
            Assert.Empty(projectRefs);
            Assert.DoesNotContain(packageRefs, p => p != null && (p.Contains("EntityFrameworkCore") || p.Contains("Stripe") || p.Contains("SkiaSharp")));
        }

        [Fact]
        public void ApplicationCsproj_HasNoInfrastructureOrPresentationDependencies()
        {
            var doc = XDocument.Load(Path.Combine(SolutionRoot, "LushThreads.Application", "LushThreads.Application.csproj"));
            var projectRefs = doc.Descendants("ProjectReference").Select(x => x.Attribute("Include")?.Value ?? "").ToList();
            var packageRefs = doc.Descendants("PackageReference").Select(x => x.Attribute("Include")?.Value ?? "").ToList();

            Assert.All(projectRefs, r => Assert.Contains("LushThreads.Domain", r));
            Assert.DoesNotContain(packageRefs, p => p.Contains("Stripe", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(packageRefs, p => p.Contains("SkiaSharp", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public void Assemblies_RespectCleanArchitectureDependencyDirection()
        {
            var domainAsm = typeof(Product).Assembly;
            var appAsm = typeof(IProductService).Assembly;

            var domainRefs = domainAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();
            Assert.DoesNotContain("LushThreads.Application", domainRefs);
            Assert.DoesNotContain("LushThreads.Infrastructure", domainRefs);
            Assert.DoesNotContain("LushThreads.Web", domainRefs);
            Assert.DoesNotContain(domainRefs, r => r.StartsWith("Microsoft.AspNetCore.Mvc"));
            Assert.DoesNotContain(domainRefs, r => r.StartsWith("Microsoft.EntityFrameworkCore"));

            var appRefs = appAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();
            Assert.DoesNotContain("LushThreads.Infrastructure", appRefs);
            Assert.DoesNotContain("LushThreads.Web", appRefs);
            Assert.DoesNotContain("Stripe.net", appRefs);
            Assert.DoesNotContain("SkiaSharp", appRefs);
        }

        [Fact]
        public void ApplicationServicesAndInterfaces_DoNotExposeHttpOrMvcTypes()
        {
            var forbiddenTypes = new[]
            {
                typeof(HttpContext),
                typeof(HttpRequest),
                typeof(HttpResponse),
                typeof(IFormFile),
                typeof(IWebHostEnvironment),
                typeof(SelectListItem)
            };

            static void AssertTypeAndGenericArgsAllowed(Type type, string context, Type[] forbidden)
            {
                if (forbidden.Contains(type) ||
                    (type.Namespace != null &&
                     (type.Namespace.StartsWith("Microsoft.AspNetCore.Mvc", StringComparison.Ordinal) ||
                      type.Namespace.StartsWith("Microsoft.AspNetCore.Http", StringComparison.Ordinal) ||
                      type.Namespace.StartsWith("Microsoft.AspNetCore.Hosting", StringComparison.Ordinal))))
                {
                    Assert.Fail($"{context} exposes forbidden web/HTTP type '{type.FullName}'.");
                }

                if (type.IsGenericType)
                {
                    foreach (var arg in type.GetGenericArguments())
                        AssertTypeAndGenericArgsAllowed(arg, context, forbidden);
                }
            }

            var appAsm = typeof(IProductService).Assembly;
            var serviceTypes = appAsm.GetTypes()
                .Where(t => (t.IsInterface && t.Namespace == "LushThreads.Application.ServiceInterfaces") ||
                            (t.IsClass && !t.IsAbstract && t.Namespace == "LushThreads.Application.Services"));

            foreach (var type in serviceTypes)
            {
                foreach (var ctor in type.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
                {
                    foreach (var param in ctor.GetParameters())
                        AssertTypeAndGenericArgsAllowed(param.ParameterType, $"{type.Name}.ctor({param.Name})", forbiddenTypes);
                }

                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    foreach (var param in method.GetParameters())
                        AssertTypeAndGenericArgsAllowed(param.ParameterType, $"{type.Name}.{method.Name}({param.Name})", forbiddenTypes);

                    AssertTypeAndGenericArgsAllowed(method.ReturnType, $"{type.Name}.{method.Name} return", forbiddenTypes);
                }
            }
        }

        [Fact]
        public void WebControllers_DoNotDirectlyDependOnDbContextOrRepositories()
        {
            var webAsm = typeof(HomeController).Assembly;
            var controllers = webAsm.GetTypes()
                .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract);

            foreach (var controller in controllers)
            {
                foreach (var ctor in controller.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
                {
                    foreach (var param in ctor.GetParameters())
                    {
                        Assert.False(typeof(Microsoft.EntityFrameworkCore.DbContext).IsAssignableFrom(param.ParameterType),
                            $"Controller {controller.Name} should not inject DbContext {param.ParameterType.Name} directly.");
                        var isGenericRepo = param.ParameterType.IsGenericType &&
                                            param.ParameterType.GetGenericTypeDefinition() == typeof(IRepository<>);
                        var isNamedRepo = param.ParameterType.Namespace == "LushThreads.Application.Interfaces" &&
                                          param.ParameterType.Name.EndsWith("Repository", StringComparison.Ordinal);
                        Assert.False(isGenericRepo || isNamedRepo,
                            $"Controller {controller.Name} should not inject {param.ParameterType.Name} directly.");
                    }
                }
            }
        }

        [Fact]
        public void InfrastructureImplementations_ImplementApplicationAbstractions()
        {
            Assert.True(typeof(IStripePaymentGateway).IsAssignableFrom(typeof(StripePaymentGateway)));
            Assert.True(typeof(IProductImageStorage).IsAssignableFrom(typeof(LocalProductImageStorage)));
            Assert.True(typeof(IAppTransactionManager).IsAssignableFrom(typeof(AppTransactionManager)));
        }
    }
}
