using System.Text.Json.Serialization;

namespace Api.Mqtt.MessageModels
{
#nullable disable
    public class IsarQueueMessage : MqttMessage
    {
        [JsonPropertyName("isar_id")]
        public string IsarId { get; set; }

        [JsonPropertyName("robot_name")]
        public string RobotName { get; set; }

        [JsonPropertyName("mission_queue_ids")]
        public List<string> MissionQueueIds { get; set; }
    }
}
