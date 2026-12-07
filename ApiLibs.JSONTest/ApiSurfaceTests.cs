using System;
using System.Linq;
using NUnit.Framework;
using ParityTesting;

namespace ApiLibs.JSONTest
{
    [Category("NoInternet")]
    public class ApiSurfaceTests
    {
        /// <summary>Public types of ApiLibs that are deliberately not in ApiLibs.JSON.</summary>
        private static readonly Type[] NotPorted = Array.Empty<Type>();

        /// <summary>Namespaces written for ApiLibs.JSON directly, with no Newtonsoft original to match.</summary>
        private static readonly string[] OnlyInJson =
        {
            "ApiLibs.JSON.Ntfy",
            "ApiLibs.JSON.Yamtrack",
        };

        /// <summary>Members only ApiLibs.JSON has: the switch from the Newtonsoft compatibility layer to plain System.Text.Json.</summary>
        private static readonly string[] Additions =
        {
            "+ ApiLibs.ApiLibsJson : static class",
            "+ ApiLibs.ApiLibsJson.Default : System.Text.Json.JsonSerializerOptions { get; }",
            "+ ApiLibs.Service.JsonOptions : System.Text.Json.JsonSerializerOptions { get; }",
        };

        private static Type Outermost(Type t) => t.DeclaringType == null ? t : Outermost(t.DeclaringType);

        [Test]
        public void PublicApiIsIdentical()
        {
            var diff = ApiSurface.Diff(Apis.Old, Apis.New,
                includeExpected: t => Apis.IsPorted(Outermost(t)) && !NotPorted.Contains(Outermost(t)),
                includeActual: t => !OnlyInJson.Contains(Outermost(t).Namespace));
            Assert.That(diff.Except(Additions), Is.Empty, "Public API differs:\n" + string.Join("\n", diff));
            Assert.That(Additions.Except(diff), Is.Empty, "Additions no longer present:\n" + string.Join("\n", Additions.Except(diff)));
        }

        [Test]
        public void PortingProgress()
        {
            var oldNamespaces = Apis.Old.GetTypes().Where(t => t.IsVisible && t.Namespace != null).Select(t => t.Namespace!).Distinct().OrderBy(n => n).ToList();
            var pending = oldNamespaces.Where(n => !Apis.PortedNamespaces.Contains(n)).ToList();
            Assert.Pass($"{oldNamespaces.Count - pending.Count} of {oldNamespaces.Count} namespaces ported. Pending: {string.Join(", ", pending)}");
        }
    }
}
