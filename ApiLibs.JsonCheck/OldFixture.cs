using System.Reflection;
using AutoFixture;
using AutoFixture.Kernel;
using Newtonsoft.Json.Linq;

namespace ApiLibs.JsonChecks
{
    /// <summary>Generates objects of the old ApiLibs classes, including the ones AutoFixture needs help with.</summary>
    internal static class OldFixture
    {
        public static Fixture Create(int seed)
        {
            var fixture = SeededFixture.Create(seed);
            fixture.Register<JToken>(() => new JValue("token"));
            fixture.Register<JObject>(() => new JObject { ["key"] = "value" });
            fixture.Register(() => new System.Globalization.RegionInfo("NL"));
            // Reddit's "edited" is false or a timestamp; AutoFixture cannot pick between the implicit operators.
            fixture.Register<bool, double, ApiLibs.Reddit.Edited>((flag, stamp) => flag ? stamp : false);
            // Abstract argument types: build their only implementation (written polymorphically).
            fixture.Map<ApiLibs.Todoist.Future.TodoistFutureCommandArgs, ApiLibs.Todoist.Future.LocationReminderFutureCommand>();
            fixture.Map<ApiLibs.NotionRest.NotionFile, ApiLibs.NotionRest.ExternalNotionFile>();
            fixture.Map<ApiLibs.OpenAI.OpenAIMessage, ApiLibs.OpenAI.UserOpenAIMessage>();
            fixture.Map<ApiLibs.OpenAI.OpenAIContent, ApiLibs.OpenAI.OpenAITextContent>();
            fixture.Map<ApiLibs.NotionRest.NotionProperty, ApiLibs.NotionRest.NumberProperty>();
            fixture.Map<ApiLibs.NotionRest.NotionDatabaseProperty, ApiLibs.NotionRest.UrlDatabaseProperty>();
            fixture.Map<ApiLibs.NotionRest.INotionBlock, ApiLibs.NotionRest.Paragraph>();
            fixture.Map<ApiLibs.NotionRest.NotionBlock, ApiLibs.NotionRest.Paragraph>();
            // Notion classes set their "type" in the constructor and the converters dispatch on it.
            fixture.Customizations.Insert(0, new KeepConstructorType());
            // PocketList.ReadingStatus throws unless status is "0", "1" or "2".
            fixture.Customize<ApiLibs.Pocket.PocketList>(c => c.With(p => p.status, (seed % 3).ToString()));
            return fixture;
        }

        private sealed class KeepConstructorType : ISpecimenBuilder
        {
            public object Create(object request, ISpecimenContext context) =>
                request is PropertyInfo { Name: "Type" } p && p.DeclaringType?.Namespace == "ApiLibs.NotionRest" ? new OmitSpecimen() : new NoSpecimen();
        }
    }
}
