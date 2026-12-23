using System;
using System.Globalization;
using NUnit.Framework;

namespace ApiLibs.V4.Test
{
    [Category("NoInternet")]
    public class ParamTest
    {
        [Test, SetCulture("nl-NL")]
        public void ValuesAreFormattedTheSameInEveryCulture()
        {
            Assert.That(new Param("a", "text").Value, Is.EqualTo("text"));
            Assert.That(new Param("a", true).Value, Is.EqualTo("true"));
            Assert.That(new Param("a", false).Value, Is.EqualTo("false"));
            Assert.That(new Param("a", -5).Value, Is.EqualTo("-5"));
            Assert.That(new Param("a", 5_000_000_000).Value, Is.EqualTo("5000000000"));
            Assert.That(new Param("a", 1.5).Value, Is.EqualTo("1.5"));
            Assert.That(new Param("a", 1.50m).Value, Is.EqualTo("1.50"));
            Assert.That(new Param("a", new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)).Value, Is.EqualTo("2026-01-02T03:04:05.0000000Z"));
            Assert.That(new Param("a", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1))).Value, Is.EqualTo("2026-01-02T03:04:05.0000000+01:00"));
        }

        [Test]
        public void NullStaysNullOrBecomesTheDefault()
        {
            Assert.That(new OParam("a", (DateTime?)null).Value, Is.Null);
            Assert.That(new OParam("a", (string)null).Value, Is.Null);
            Assert.That(new DParam("a", (int?)null, 20).Value, Is.EqualTo("20"));
            Assert.That(new DParam("a", 10, 20).Value, Is.EqualTo("10"));
            Assert.That(new DParam("a", (string)null, "b").Value, Is.EqualTo("b"));
        }
    }
}
