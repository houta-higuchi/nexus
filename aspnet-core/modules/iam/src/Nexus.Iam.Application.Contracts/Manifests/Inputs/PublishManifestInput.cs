using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.Iam.Manifests;

// Preserve case, duplicate properties and absent values until protocol validation.
[JsonConverter(typeof(Converter))]
public sealed class PublishManifestInput
{
    private readonly JsonElement _manifest;

    public PublishManifestInput(JsonElement manifest)
    {
        _manifest = manifest;
    }

    public JsonElement Manifest
    {
        get { return _manifest; }
    }

    private sealed class Converter : JsonConverter<PublishManifestInput>
    {
        public Converter()
        {
        }

        public override PublishManifestInput Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            new PublishManifestInput(JsonElement.ParseValue(ref reader));

        public override void Write(Utf8JsonWriter writer, PublishManifestInput value, JsonSerializerOptions options) =>
            value.Manifest.WriteTo(writer);
    }
}
