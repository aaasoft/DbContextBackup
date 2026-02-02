using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DbContextBackup.Test.Model
{
    [JsonSerializable(typeof(Book))]
    [JsonSerializable(typeof(User))]
    [JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    public partial class ModesJsonSerializerContext : JsonSerializerContext
    {
        public static ModesJsonSerializerContext Default2 { get; } = new ModesJsonSerializerContext(new JsonSerializerOptions()
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }
}
