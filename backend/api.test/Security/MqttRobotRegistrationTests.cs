using System.Diagnostics.Metrics;
using System.Threading.Tasks;
using Api.Database.Models;
using Api.EventHandlers;
using Api.Mqtt.MessageModels;
using Api.Services;
using Api.Services.Events;
using Api.Services.Models;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Api.Test.Security
{
    public class MqttRobotRegistrationTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RobotInfoRegistersUnknownRobotAndUpdatesEndpointOfKnownRobot(bool registered)
        {
            var robot = new Robot
            {
                Id = "robot",
                IsarId = "isar",
                Host = "old.example",
                Port = 3000,
                CurrentInstallation = new Installation { InstallationCode = "BBB" },
                RobotCapabilities = [],
            };
            var robots = new Mock<IRobotService>(MockBehavior.Strict);
            robots
                .Setup(s => s.ReadByIsarId(robot.IsarId, true, false))
                .ReturnsAsync(registered ? robot : null);
            if (registered)
                robots.Setup(s => s.Update(robot)).Returns(Task.CompletedTask);
            else
            {
                robots
                    .Setup(s => s.ReadByIsarId(robot.IsarId, true, true))
                    .ReturnsAsync((Robot?)null);
                robots
                    .Setup(s =>
                        s.CreateFromQuery(
                            It.Is<CreateRobotQuery>(q =>
                                q.IsarId == robot.IsarId
                                && q.Host == "new.example"
                                && q.Port == 8080
                                && q.CurrentInstallationCode == "BBB"
                            )
                        )
                    )
                    .ReturnsAsync(robot);
            }

            Publish(
                robots.Object,
                new IsarRobotInfoMessage
                {
                    IsarId = robot.IsarId,
                    RobotName = robot.Name,
                    CurrentInstallation = "BBB",
                    DocumentationQueries = [],
                    SerialNumber = robot.SerialNumber,
                    Host = "new.example",
                    Port = 8080,
                    Capabilities = [RobotCapabilitiesEnum.take_image],
                }
            );

            if (registered)
            {
                Assert.Equal("new.example", robot.Host);
                Assert.Equal(8080, robot.Port);
                Assert.Collection(robot.RobotCapabilities!, capability =>
                    Assert.Equal(RobotCapabilitiesEnum.take_image, capability)
                );
            }
            robots.VerifyAll();
            robots.VerifyNoOtherCalls();
        }

        [Fact]
        public void RobotInfoRestoresDeprecatedRobot()
        {
            var robot = new Robot();
            var robots = new Mock<IRobotService>(MockBehavior.Strict);
            robots.Setup(s => s.ReadByIsarId(robot.IsarId, true, false)).ReturnsAsync((Robot?)null);
            robots.Setup(s => s.ReadByIsarId(robot.IsarId, true, true)).ReturnsAsync(robot);
            robots.Setup(s => s.UpdateDeprecated(robot.Id, false)).Returns(Task.CompletedTask);

            Publish(
                robots.Object,
                new IsarRobotInfoMessage { IsarId = robot.IsarId, Port = robot.Port }
            );

            robots.VerifyAll();
            robots.VerifyNoOtherCalls();
        }

        private static void Publish(IRobotService robots, IsarRobotInfoMessage message)
        {
            using var services = new ServiceCollection()
                .AddScoped(_ => robots)
                .BuildServiceProvider();
            using var cache = new MemoryCache(new MemoryCacheOptions());
            using var meter = new Meter(nameof(MqttRobotRegistrationTests));
            var events = new EventAggregatorSingletonService();
            using var handler = new MqttEventHandler(
                NullLogger<MqttEventHandler>.Instance,
                services.GetRequiredService<IServiceScopeFactory>(),
                cache,
                meter,
                events
            );

            // All mocked tasks are already completed, so the event callback finishes inline.
            events.Publish(message);
        }
    }
}
