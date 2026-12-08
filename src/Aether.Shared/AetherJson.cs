using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace Aether.Shared
{
    /// <summary>One JSON configuration for every AETHER file: camelCase, indented, tolerant of unknown fields.</summary>
    public static class AetherJson
    {
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false } },
            Formatting = Formatting.Indented,
            MissingMemberHandling = MissingMemberHandling.Ignore,
            NullValueHandling = NullValueHandling.Ignore,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
        };

        public static string Serialize(object value) => JsonConvert.SerializeObject(value, Settings);

        /// <summary>Throws <see cref="JsonException"/> on malformed input or a null document.</summary>
        public static T Deserialize<T>(string json) where T : class
            => JsonConvert.DeserializeObject<T>(json, Settings) ?? throw new JsonSerializationException("JSON document was empty.");
    }
}
