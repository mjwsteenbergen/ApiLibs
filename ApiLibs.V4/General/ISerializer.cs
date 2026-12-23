namespace ApiLibs.V4
{
    /// <summary>Turns request bodies into text and response text into objects. Each service has exactly one.</summary>
    public interface ISerializer
    {
        /// <summary>The content type of request bodies written by this serializer, e.g. "application/json".</summary>
        string ContentType { get; }
        string Serialize(object value);
        T Deserialize<T>(string text);
    }
}
