using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Api.Controllers;
using Api.Controllers.Models;
using Api.Database.Context;
using Api.Database.Models;
using Api.Services;
using Api.Test.Database;
using Api.Utilities;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Testcontainers.PostgreSql;
using Xunit;

namespace Api.Test.HostedServices;

public class TestComputedAutoSchedules : IAsyncLifetime
{
    private PostgreSqlContainer _container = null!;
    private SchedulingFactory _factory = null!;
    private IServiceScope _scope = null!;
    private FlotillaDbContext _context = null!;
    private IMissionDefinitionService _definitions = null!;
    private IMissionRunService _runs = null!;
    private MissionDefinition _definition = null!;
    private Robot _robot = null!;
    private AutoScheduleService _service = null!;
    private AutoScheduleJobs _registry = null!;
    private readonly Clock _clock = new();
    private readonly RetryInterceptor _retry = new();
    private readonly Mock<IIsarService> _isar = new();
    private readonly Mock<IBackgroundJobClient> _jobs = new(MockBehavior.Strict);
    private readonly Mock<ISignalRService> _signals = new();
    private int _jobNumber;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.Parse("2026-10-16T20:00:00Z");

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class RetryInterceptor : SaveChangesInterceptor
    {
        public Exception? PermanentFailure;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (eventData.Context!.ChangeTracker.Entries<MissionRun>().Any())
            {
                Assert.Null(eventData.Context.Database.CurrentTransaction);
                if (PermanentFailure != null)
                {
                    throw PermanentFailure;
                }
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class SchedulingFactory : TestWebApplicationFactory<Program>
    {
        private readonly string _connectionString;
        private readonly RetryInterceptor _retry;
        private readonly ISignalRService _signals;
        private readonly IIsarService _isar;

        public SchedulingFactory(
            string connectionString,
            RetryInterceptor retry,
            ISignalRService signals,
            IIsarService isar
        )
            : base(connectionString)
        {
            _connectionString = connectionString;
            _retry = retry;
            _signals = signals;
            _isar = isar;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services =>
            {
                services.AddScoped<FlotillaDbContext>(_ => new FlotillaDbContext(
                    new DbContextOptionsBuilder<FlotillaDbContext>()
                        .UseNpgsql(_connectionString, o => o.EnableRetryOnFailure())
                        .AddInterceptors(_retry)
                        .Options
                ));
                services.AddScoped<IIsarService>(_ => _isar);
                services.AddScoped<IMissionRunService>(provider =>
                    ActivatorUtilities.CreateInstance<MissionRunService>(provider, _signals)
                );
                services.AddScoped<IMissionSchedulingService>(provider =>
                    ActivatorUtilities.CreateInstance<MissionSchedulingService>(provider, _signals)
                );
            });
        }
    }

    public async ValueTask InitializeAsync()
    {
        var setup = await TestSetupHelpers.ConfigurePostgreSqlDatabase();
        _container = setup.Item1;
        await setup.Item3.DisposeAsync();
        _factory = new SchedulingFactory(setup.Item2, _retry, _signals.Object, _isar.Object);
        _scope = _factory.Services.CreateScope();
        var services = _scope.ServiceProvider;
        _context = services.GetRequiredService<FlotillaDbContext>();
        _definitions = services.GetRequiredService<IMissionDefinitionService>();
        _runs = services.GetRequiredService<IMissionRunService>();
        var database = services.GetRequiredService<DatabaseUtilities>();
        var installation = await database.NewInstallation();
        var plant = await database.NewPlant(installation.InstallationCode);
        var area = await database.NewInspectionArea(installation.InstallationCode, plant.PlantCode);
        _robot = await database.NewRobot(RobotStatus.Home, installation, area.Id);
        _definition = await database.NewMissionDefinition(
            null,
            installation.InstallationCode,
            area,
            [
                new TaskDefinition
                {
                    Index = 1,
                    RobotPose = new Pose(),
                    TargetPosition = new Position(),
                    SensorType = SensorType.Image,
                },
            ],
            writeToDatabase: true
        );
        _jobs
            .Setup(j => j.Create(It.IsAny<Job>(), It.IsAny<IState>()))
            .Returns(() => $"job-{Interlocked.Increment(ref _jobNumber)}");
        _registry = new AutoScheduleJobs(_clock);
        _service = Worker(services);
        _definition = await UpdateSchedule([
            new TimeAndDay(DayOfWeek.Friday, new TimeOnly(23, 0)),
            new TimeAndDay(DayOfWeek.Saturday, new TimeOnly(1, 0)),
            new TimeAndDay(DayOfWeek.Saturday, new TimeOnly(22, 0)),
            new TimeAndDay(DayOfWeek.Sunday, new TimeOnly(1, 0)),
        ]);
        _context.ChangeTracker.Clear();
        _signals.Invocations.Clear();
    }

    private AutoScheduleService Worker(
        IServiceProvider services,
        AutoScheduleJobs? registry = null
    ) =>
        new(
            NullLogger<AutoScheduleService>.Instance,
            services.GetRequiredService<IMissionDefinitionService>(),
            services.GetRequiredService<IRobotService>(),
            services.GetRequiredService<IMissionSchedulingService>(),
            _signals.Object,
            services.GetRequiredService<IAccessRoleService>(),
            _jobs.Object,
            services.GetRequiredService<FlotillaDbContext>(),
            _clock,
            registry ?? _registry
        );

    private async Task<MissionDefinition> UpdateSchedule(IList<TimeAndDay> times)
    {
        _context.ChangeTracker.Clear();
        var controller = ActivatorUtilities.CreateInstance<MissionDefinitionController>(
            _scope.ServiceProvider,
            _service
        );
        var result = await controller.UpdateMissionDefinitionById(
            _definition.Id,
            new UpdateMissionDefinitionQuery
            {
                SchedulingTimesCETperWeek =
                [
                    .. times.Select(t => new TimeAndDayQuery
                    {
                        DayOfWeek = t.DayOfWeek,
                        TimeOfDay = t.TimeOfDay,
                    }),
                ],
            }
        );
        Assert.NotNull(result.Value);
        return (await _definitions.ReadById(_definition.Id))!;
    }

    public async ValueTask DisposeAsync()
    {
        _scope?.Dispose();
        if (_factory != null)
            await _factory.DisposeAsync();
        if (_container != null)
            await _container.DisposeAsync();
    }

    private async Task<AutoScheduleOccurrenceResponse> Next() =>
        (await _service.ReadUpcoming(_definition.InstallationCode))[0];

    private Task Dispatch(AutoScheduleOccurrenceResponse next) =>
        _service.DispatchOccurrence(_definition.Id, next.ScheduledAt);

    private Task<long> PersistedSkipId(DateTimeOffset scheduledAt) =>
        _context
            .AutoScheduleSkips.Where(s =>
                s.MissionDefinition.Id == _definition.Id && s.ScheduledAt == scheduledAt
            )
            .Select(s => s.Id)
            .SingleAsync(Token);

    private Task<MissionRun> Persisted() =>
        _context
            .MissionRuns.Include(r => r.Tasks)
            .Include(r => r.Robot)
            .SingleAsync(r => r.MissionId == _definition.Id, Token);

    [Fact]
    public async Task UnskipRejectsForeignOutOfWindowAndReplacedSkipIds()
    {
        var next = await Next();
        await _service.SkipOccurrence(_definition, next.ScheduledAt);
        var originalSkipId = await PersistedSkipId(next.ScheduledAt);
        _context.ChangeTracker.Clear();
        var other = await _scope
            .ServiceProvider.GetRequiredService<DatabaseUtilities>()
            .NewMissionDefinition(
                null,
                _definition.InstallationCode,
                _definition.InspectionArea,
                [
                    new TaskDefinition
                    {
                        Index = 1,
                        RobotPose = new Pose(),
                        TargetPosition = new Position(),
                        SensorType = SensorType.Image,
                    },
                ],
                writeToDatabase: true
            );
        var foreign = new AutoScheduleSkip
        {
            MissionDefinition = await _context
                .MissionDefinitions.AsTracking()
                .SingleAsync(d => d.Id == other.Id, Token),
            ScheduledAt = next.ScheduledAt,
        };
        var outsideWindow = new AutoScheduleSkip
        {
            MissionDefinition = await _context
                .MissionDefinitions.AsTracking()
                .SingleAsync(d => d.Id == _definition.Id, Token),
            ScheduledAt = next.ScheduledAt.AddDays(7),
        };
        _context.AutoScheduleSkips.AddRange(foreign, outsideWindow);
        await _context.SaveChangesAsync(Token);
        _signals.Invocations.Clear();
        Assert.False(await _service.UnskipOccurrence(_definition, foreign.Id));
        Assert.False(await _service.UnskipOccurrence(_definition, outsideWindow.Id));
        Assert.Equal(3, await _context.AutoScheduleSkips.CountAsync(Token));
        Assert.Empty(_signals.Invocations);
        Assert.True(await _service.UnskipOccurrence(_definition, originalSkipId));
        Assert.True(await _service.SkipOccurrence(_definition, next.ScheduledAt));
        var replacementId = await PersistedSkipId(next.ScheduledAt);
        Assert.NotEqual(originalSkipId, replacementId);
        Assert.False(await _service.UnskipOccurrence(_definition, originalSkipId));
        Assert.Equal(replacementId, await PersistedSkipId(next.ScheduledAt));
    }

    [Fact]
    public async Task IsarRejectionSoftDeletesMissionRun()
    {
        var next = await Next();
        _clock.Now = next.ScheduledAt;
        _isar
            .Setup(s => s.ScheduleMission(It.IsAny<Robot>(), It.IsAny<MissionRun>()))
            .ThrowsAsync(new MissionException("ISAR rejected mission", 400));

        await Dispatch(next);

        var run = await Persisted();
        Assert.True(run.IsDeprecated);
        Assert.Null(await _runs.ReadById(run.Id));
        _isar.Verify(
            s => s.ScheduleMission(It.IsAny<Robot>(), It.Is<MissionRun>(r => r.Id == run.Id)),
            Times.Once
        );
        _signals.Verify(
            s =>
                s.SendMessageAsync(
                    "Mission run deleted",
                    It.IsAny<Installation>(),
                    It.IsAny<MissionRunResponse>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task SaveFailureDoesNotCallIsar()
    {
        var next = await Next();
        _clock.Now = next.ScheduledAt;
        _retry.PermanentFailure = new InvalidOperationException("Simulated save failure");

        await Dispatch(next);

        Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
        _isar.VerifyNoOtherCalls();
        _signals.Verify(
            s =>
                s.SendMessageAsync(
                    "Mission run created",
                    It.IsAny<Installation>(),
                    It.IsAny<MissionRunResponse>()
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task UpcomingIsDerivedAndReconciliationDoesNotDuplicateJobs()
    {
        var upcoming = await _service.ReadUpcoming(_definition.InstallationCode);
        Assert.Equal(3, upcoming.Count);
        Assert.Equal(_clock.Now.AddHours(24), upcoming[^1].ScheduledAt);
        Assert.All(upcoming, o => Assert.Equal(AutoScheduleOccurrenceStatus.Scheduled, o.Status));
        Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
        Assert.Empty(await _context.AutoScheduleSkips.ToListAsync(Token));
        using var a = _factory.Services.CreateScope();
        using var b = _factory.Services.CreateScope();
        await Task.WhenAll(
            Worker(a.ServiceProvider).Reconcile(_definition),
            Worker(b.ServiceProvider).Reconcile(_definition)
        );
        Assert.Equal(4, _jobNumber);
        Assert.All(_jobs.Invocations, i =>
        {
            var job = Assert.IsType<Job>(i.Arguments[0]);
            var state = Assert.IsType<ScheduledState>(i.Arguments[1]);
            Assert.Equal(((DateTimeOffset)job.Args[1]).UtcDateTime, state.EnqueueAt);
        });
    }

    [Fact]
    public async Task SkipsSurviveRestartAndRemovingAndReaddingWeeklySlots()
    {
        var next = await Next();
        var frequency = _definition.AutoScheduleFrequency!.SchedulingTimesCETperWeek;
        using var concurrent = _factory.Services.CreateScope();
        var skips = await Task.WhenAll(
            _service.SkipOccurrence(_definition, next.ScheduledAt),
            Worker(concurrent.ServiceProvider).SkipOccurrence(_definition, next.ScheduledAt)
        );
        Assert.All(skips, Assert.True);
        Assert.DoesNotContain(_context.ChangeTracker.Entries<AutoScheduleSkip>(), e =>
            e.State == EntityState.Added
        );
        Assert.DoesNotContain(
            concurrent
                .ServiceProvider.GetRequiredService<FlotillaDbContext>()
                .ChangeTracker.Entries<AutoScheduleSkip>(),
            e => e.State == EntityState.Added
        );
        var savedSkip = await _context.AutoScheduleSkips.SingleAsync(Token);
        Assert.True(savedSkip.Id > 0);
        Assert.True(await _service.SkipOccurrence(_definition, next.ScheduledAt));
        Assert.Empty(_context.ChangeTracker.Entries<AutoScheduleSkip>());
        Assert.Equal(savedSkip.Id, (await _context.AutoScheduleSkips.SingleAsync(Token)).Id);
        await UpdateSchedule([]);
        Assert.Empty(await _service.ReadUpcoming(_definition.InstallationCode));
        await UpdateSchedule(frequency);
        using var scope = _factory.Services.CreateScope();
        var restarted = Worker(scope.ServiceProvider, new AutoScheduleJobs(_clock));
        await restarted.Reconcile(_definition);
        Assert.Equal(
            AutoScheduleOccurrenceStatus.Skipped,
            (await restarted.ReadUpcoming(_definition.InstallationCode))[0].Status
        );
        Assert.Single(await _context.AutoScheduleSkips.ToListAsync(Token));
        _clock.Now = next.ScheduledAt;
        await restarted.DispatchOccurrence(_definition.Id, next.ScheduledAt);
        Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
        _isar.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UnskipAfterRestartRegistersMissingJobAtOriginalTimeAndNotifiesAfterCommit()
    {
        var next = await Next();
        var tomorrow = (await _service.ReadUpcoming(_definition.InstallationCode))[1];
        await _service.SkipOccurrence(_definition, next.ScheduledAt);
        await _service.SkipOccurrence(_definition, tomorrow.ScheduledAt);
        using var scope = _factory.Services.CreateScope();
        var restarted = Worker(scope.ServiceProvider, new AutoScheduleJobs(_clock));
        await restarted.Reconcile(_definition);
        var before = _jobNumber;
        _signals
            .Setup(s =>
                s.ReportAutoScheduleToSignalR(
                    "unskipAutoMission",
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                )
            )
            .Callback(() =>
            {
                using var readScope = _factory.Services.CreateScope();
                Assert.Equal(
                    tomorrow.ScheduledAt,
                    Assert
                        .Single(
                            readScope
                                .ServiceProvider.GetRequiredService<FlotillaDbContext>()
                                .AutoScheduleSkips.ToList()
                        )
                        .ScheduledAt
                );
            });
        var skipId = await PersistedSkipId(next.ScheduledAt);
        Assert.True(await restarted.UnskipOccurrence(_definition, skipId));
        Assert.Equal(before + 1, _jobNumber);
        var invocation = _jobs.Invocations.Last();
        Assert.Equal(
            next.ScheduledAt.UtcDateTime,
            Assert.IsType<ScheduledState>(invocation.Arguments[1]).EnqueueAt
        );
        Assert.Equal(next.ScheduledAt, Assert.IsType<Job>(invocation.Arguments[0]).Args[1]);
        _signals.Verify(
            s =>
                s.ReportAutoScheduleToSignalR(
                    "unskipAutoMission",
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                ),
            Times.Once
        );
        await restarted.Reconcile(_definition);
        Assert.False(await restarted.UnskipOccurrence(_definition, skipId));
        Assert.Equal(before + 1, _jobNumber);
        _clock.Now = next.ScheduledAt;
        await restarted.DispatchOccurrence(_definition.Id, next.ScheduledAt);
        var run = await Persisted();
        Assert.Equal(_definition.Id, run.MissionId);
        Assert.False(run.IsDeprecated);
        _isar.Verify(
            s =>
                s.ScheduleMission(
                    It.Is<Robot>(r => r.Id == _robot.Id),
                    It.Is<MissionRun>(r => r.Id == run.Id)
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task LegacyFractionalScheduleSurvivesUnrelatedEditAndSkipEndpointsUseExactTimestamps()
    {
        var instant = _clock.Now.AddHours(1).AddMicroseconds(123456);
        var local = TimeZoneInfo.ConvertTime(instant, TimeZoneUtilities.CetZone);
        await UpdateSchedule([
            new TimeAndDay(local.DayOfWeek, TimeOnly.FromDateTime(local.DateTime)),
        ]);
        await using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddScoped<IAutoScheduleService>(provider => Worker(provider))
            )
        );
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            TestAuthHandler.AuthenticationScheme
        );
        using var renamed = await client.PatchAsJsonAsync(
            $"missions/definitions/{_definition.Id}",
            new { name = "Renamed without changing the schedule" },
            Token
        );
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var path = $"missions/definitions/{_definition.Id}/skip-auto-mission";
        var options = TestSetupHelpers.ConfigureJsonSerializerOptions();
        var upcoming = await client.GetFromJsonAsync<AutoScheduleOccurrenceResponse[]>(
            $"missions/definitions/auto-scheduled?installationCode={_definition.InstallationCode}",
            options,
            Token
        );
        Assert.Equal(instant, Assert.Single(upcoming!).ScheduledAt);
        using var skipped = await client.PutAsJsonAsync(path, new { scheduledAt = instant }, Token);
        Assert.Equal(HttpStatusCode.NoContent, skipped.StatusCode);
        Assert.Equal(instant, (await _context.AutoScheduleSkips.SingleAsync(Token)).ScheduledAt);
        upcoming = await client.GetFromJsonAsync<AutoScheduleOccurrenceResponse[]>(
            $"missions/definitions/auto-scheduled?installationCode={_definition.InstallationCode}",
            options,
            Token
        );
        var occurrence = Assert.Single(upcoming!);
        Assert.Equal(AutoScheduleOccurrenceStatus.Skipped, occurrence.Status);
        Assert.Equal((await PersistedSkipId(instant)).ToString(), occurrence.SkipId);
        var undoPath = $"missions/definitions/{_definition.Id}/auto-schedule-skips";
        using var restored = await client.DeleteAsync($"{undoPath}/{occurrence.SkipId}", Token);
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        Assert.Empty(await _context.AutoScheduleSkips.ToListAsync(Token));
        using var missing = await client.PutAsJsonAsync(path, new { }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        foreach (var id in new[] { "0", "-1", "invalid" })
        {
            using var invalid = await client.DeleteAsync($"{undoPath}/{id}", Token);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
    }

    [Fact]
    public async Task ScheduleEndpointRequiresWholeSecondsWithoutRoundingOrPartiallySaving()
    {
        await using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddScoped<IAutoScheduleService>(provider => Worker(provider))
            )
        );
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            TestAuthHandler.AuthenticationScheme
        );
        var path = $"missions/definitions/{_definition.Id}";
        var originalName = _definition.Name;
        var originalNext = (await Next()).ScheduledAt;
        var jobsBefore = _jobNumber;
        foreach (var time in new[] { "23:00:00.0000001", "23:00:00.123456", "23:00:00.9999999" })
        {
            using var invalid = await client.PatchAsJsonAsync(
                path,
                new
                {
                    name = "Must not be saved",
                    schedulingTimesCETperWeek = new[]
                    {
                        new { dayOfWeek = "Friday", timeOfDay = time },
                    },
                },
                Token
            );
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Contains("whole seconds", await invalid.Content.ReadAsStringAsync(Token));
        }
        Assert.Equal(originalName, (await _definitions.ReadById(_definition.Id))!.Name);
        Assert.Equal(originalNext, (await Next()).ScheduledAt);
        Assert.Equal(jobsBefore, _jobNumber);
        Assert.Empty(_signals.Invocations);

        using var updated = await client.PatchAsJsonAsync(
            path,
            new
            {
                schedulingTimesCETperWeek = new[]
                {
                    new { dayOfWeek = "Friday", timeOfDay = "23:00:00" },
                    new { dayOfWeek = "Friday", timeOfDay = "23:00:01" },
                },
            },
            Token
        );
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var occurrences = await _service.ReadUpcoming(_definition.InstallationCode);
        Assert.Equal(
            new[] { _clock.Now.AddHours(1), _clock.Now.AddHours(1).AddSeconds(1) },
            occurrences.Select(o => o.ScheduledAt)
        );
        var scheduledAt = occurrences[1].ScheduledAt;
        using var wrongTimestamp = await client.PutAsJsonAsync(
            $"{path}/skip-auto-mission",
            new { scheduledAt = scheduledAt.AddMicroseconds(1) },
            Token
        );
        Assert.Equal(HttpStatusCode.Conflict, wrongTimestamp.StatusCode);
        using var skipped = await client.PutAsJsonAsync(
            $"{path}/skip-auto-mission",
            new { scheduledAt },
            Token
        );
        Assert.Equal(HttpStatusCode.NoContent, skipped.StatusCode);
        Assert.Equal(
            scheduledAt,
            (await _context.AutoScheduleSkips.SingleAsync(Token)).ScheduledAt
        );
        using var restored = await client.DeleteAsync(
            $"{path}/auto-schedule-skips/{await PersistedSkipId(scheduledAt)}",
            Token
        );
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        Assert.Empty(await _context.AutoScheduleSkips.ToListAsync(Token));
    }

    [Fact]
    public async Task FailedUnskipRegistrationRollsBackSkipRemovalWithoutSuccessNotification()
    {
        var next = await Next();
        await _service.SkipOccurrence(_definition, next.ScheduledAt);
        using var scope = _factory.Services.CreateScope();
        var restarted = Worker(scope.ServiceProvider, new AutoScheduleJobs(_clock));
        _jobs
            .Setup(j => j.Create(It.IsAny<Job>(), It.IsAny<IState>()))
            .Throws(new InvalidOperationException("Registration unavailable"));
        _signals.Invocations.Clear();
        var skipId = await PersistedSkipId(next.ScheduledAt);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            restarted.UnskipOccurrence(_definition, skipId)
        );
        Assert.Single(await _context.AutoScheduleSkips.ToListAsync(Token));
        Assert.Equal(AutoScheduleOccurrenceStatus.Skipped, (await Next()).Status);
        Assert.Empty(_signals.Invocations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SkipChangesRejectInvalidPastRemovedAndOutOfWindowOccurrences(bool skip)
    {
        var next = await Next();
        await _service.SkipOccurrence(_definition, next.ScheduledAt);
        var skipId = await PersistedSkipId(next.ScheduledAt);
        Task<bool> Change() =>
            skip
                ? _service.SkipOccurrence(_definition, next.ScheduledAt)
                : _service.UnskipOccurrence(_definition, skipId);

        var outside = _definition
            .AutoScheduleFrequency!.GetSchedulingInstants(
                _clock.Now.AddHours(24),
                _clock.Now.AddHours(48)
            )
            .Single();
        _signals.Invocations.Clear();
        foreach (
            var instant in new[]
            {
                default(DateTimeOffset),
                next.ScheduledAt.AddSeconds(1),
                outside,
            }
        )
            Assert.False(await _service.SkipOccurrence(_definition, instant));
        Assert.False(await _service.UnskipOccurrence(_definition, long.MaxValue));
        Assert.Empty(_signals.Invocations);
        var frequency = _definition.AutoScheduleFrequency!.SchedulingTimesCETperWeek;
        await UpdateSchedule([]);
        Assert.False(await Change());
        await UpdateSchedule(frequency);
        _clock.Now = next.ScheduledAt;
        Assert.False(await Change());
        Assert.Single(await _context.AutoScheduleSkips.ToListAsync(Token));
        await Dispatch(next);
        Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
        _isar.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExactEligibilityAndSequentialJobsEachCreateNewMissionRun()
    {
        var next = await Next();
        _clock.Now = next.ScheduledAt.AddTicks(-1);
        await Dispatch(next);
        Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
        _isar.VerifyNoOtherCalls();

        _isar
            .Setup(s => s.ScheduleMission(It.IsAny<Robot>(), It.IsAny<MissionRun>()))
            .Returns(
                async (Robot _, MissionRun run) =>
                {
                    using var readScope = _factory.Services.CreateScope();
                    var persisted = await readScope
                        .ServiceProvider.GetRequiredService<FlotillaDbContext>()
                        .MissionRuns.Include(r => r.Tasks)
                        .SingleAsync(r => r.Id == run.Id, Token);
                    Assert.False(persisted.IsDeprecated);
                    Assert.Single(persisted.Tasks);
                }
            );

        _clock.Now = next.ScheduledAt;
        await Dispatch(next);
        await Dispatch(next);
        var runs = await _context.MissionRuns.ToListAsync(Token);
        Assert.Equal(2, runs.Count);
        Assert.All(runs, r => Assert.False(r.IsDeprecated));
        _isar.Verify(
            s => s.ScheduleMission(It.IsAny<Robot>(), It.IsAny<MissionRun>()),
            Times.Exactly(2)
        );
        _signals.Verify(
            s =>
                s.SendMessageAsync(
                    "Mission run created",
                    It.IsAny<Installation>(),
                    It.IsAny<MissionRunResponse>()
                ),
            Times.Exactly(2)
        );
    }

    [Fact]
    public async Task RestartDoesNotCatchUpButLiveProcessLateJobRemainsEligible()
    {
        var next = await Next();
        _clock.Now = next.ScheduledAt.AddMinutes(10);
        using var scope = _factory.Services.CreateScope();
        var restarted = Worker(scope.ServiceProvider, new AutoScheduleJobs(_clock));
        var jobsBefore = _jobNumber;
        await restarted.Reconcile(_definition);
        Assert.Equal(jobsBefore + 3, _jobNumber);
        await restarted.DispatchOccurrence(_definition.Id, next.ScheduledAt);
        Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
        _isar.VerifyNoOtherCalls();
        await Dispatch(next);
        var run = await Persisted();
        Assert.False(run.IsDeprecated);
        _isar.Verify(
            s => s.ScheduleMission(It.IsAny<Robot>(), It.Is<MissionRun>(r => r.Id == run.Id)),
            Times.Once
        );
    }

    [Fact]
    public async Task RemovedOrDeletedDefinitionMakesPreviouslyRegisteredJobHarmless()
    {
        var next = await Next();
        var frequency = _definition.AutoScheduleFrequency!.SchedulingTimesCETperWeek;
        await UpdateSchedule([]);
        _clock.Now = next.ScheduledAt;
        await Dispatch(next);
        Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
        await UpdateSchedule(frequency);
        await _definitions.Delete(_definition.Id);
        await Dispatch(next);
        Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
        _isar.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SuccessfulRunReferenceAndDeprecationStillPersist()
    {
        var database = _scope.ServiceProvider.GetRequiredService<DatabaseUtilities>();
        var runId = (await database.NewMissionRun(_definition, _robot, writeToDatabase: true)).Id;
        await _context
            .MissionRuns.Where(r => r.Id == runId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, MissionStatus.Successful), Token);
        _context.ChangeTracker.Clear();
        await _definitions.UpdateLastSuccessfulMissionRun(runId, _definition.Id);
        await _definitions.UpdateLastSuccessfulMissionRun(runId, _definition.Id);
        Assert.Equal(runId, (await _definitions.ReadById(_definition.Id))!.LastSuccessfulRun!.Id);

        var controller = ActivatorUtilities.CreateInstance<MissionDefinitionController>(
            _scope.ServiceProvider,
            _service
        );
        await controller.UpdateMissionDefinitionIsDeprecatedById(
            _definition.Id,
            new UpdateMissionDefinitionIsDeprecatedQuery { IsDeprecated = true }
        );
        Assert.Null(await _definitions.ReadById(_definition.Id));
        Assert.True(
            await _context.MissionDefinitions.AnyAsync(
                d => d.Id == _definition.Id && d.IsDeprecated,
                Token
            )
        );
        Assert.Single(await _context.MissionRuns.ToListAsync(Token));
    }

    [Fact]
    public async Task DispatchUsesCurrentTaskSnapshotAndRobotAssignment()
    {
        var next = await Next();
        var current = (await _definitions.ReadById(_definition.Id))!;
        current.Tasks[0].TagId = "edited-task";
        await _definitions.Update(current);
        var database = _scope.ServiceProvider.GetRequiredService<DatabaseUtilities>();
        var replacement = await database.NewRobot(
            RobotStatus.Home,
            _definition.InspectionArea.Installation,
            _definition.InspectionArea.Id
        );
        await _context
            .Robots.Where(r => r.Id == _robot.Id)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.CurrentInspectionAreaId, (string?)null),
                Token
            );

        Robot? scheduledRobot = null;
        MissionRun? scheduledRun = null;
        _isar
            .Setup(s => s.ScheduleMission(It.IsAny<Robot>(), It.IsAny<MissionRun>()))
            .Returns(
                async (Robot robot, MissionRun run) =>
                {
                    scheduledRobot = robot;
                    scheduledRun = run;
                    using var readScope = _factory.Services.CreateScope();
                    var persisted = await readScope
                        .ServiceProvider.GetRequiredService<FlotillaDbContext>()
                        .MissionRuns.Include(r => r.Tasks)
                        .SingleAsync(r => r.Id == run.Id, Token);
                    Assert.Equal("edited-task", Assert.Single(persisted.Tasks).TagId);
                }
            );

        _clock.Now = next.ScheduledAt;
        await Dispatch(next);
        var run = await Persisted();
        Assert.False(run.IsDeprecated);
        Assert.Equal(replacement.Id, run.Robot.Id);
        Assert.Equal("edited-task", Assert.Single(run.Tasks).TagId);
        Assert.Equal(next.ScheduledAt.UtcDateTime, run.CreationTime);
        Assert.NotNull(scheduledRobot);
        Assert.NotNull(scheduledRun);
        Assert.Equal(replacement.Id, scheduledRobot.Id);
        Assert.Equal(run.Id, scheduledRun.Id);
        Assert.Equal("edited-task", Assert.Single(scheduledRun.Tasks).TagId);
        _isar.Verify(s => s.ScheduleMission(It.IsAny<Robot>(), It.IsAny<MissionRun>()), Times.Once);
        _signals.Verify(
            s =>
                s.SendMessageAsync(
                    "Mission run created",
                    It.IsAny<Installation>(),
                    It.IsAny<MissionRunResponse>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task CombinedPatchKeepsExplicitEditsAndTaskOnlyPatchKeepsSchedule()
    {
        var controller = ActivatorUtilities.CreateInstance<MissionDefinitionController>(
            _scope.ServiceProvider,
            _service
        );
        var originalFrequency = _definition.AutoScheduleFrequency!.SchedulingTimesCETperWeek;
        var query = new UpdateMissionDefinitionQuery
        {
            Name = "combined name",
            Comment = "combined comment",
            SchedulingTimesCETperWeek = [],
            Tasks =
            [
                new TaskQuery
                {
                    TagId = "combined task",
                    AnalysisTypes = [],
                    SensorType = SensorType.Image,
                    RobotPose = new Pose(),
                    TargetPosition = new Position(),
                },
                new TaskQuery
                {
                    TagId = "second task",
                    AnalysisTypes = [],
                    SensorType = SensorType.Image,
                    RobotPose = new Pose(),
                    TargetPosition = new Position(),
                },
            ],
        };
        await controller.UpdateMissionDefinitionById(_definition.Id, query);
        var actual = (await _definitions.ReadById(_definition.Id))!;
        Assert.Equal(query.Name, actual.Name);
        Assert.Equal(query.Comment, actual.Comment);
        Assert.Equal(2, actual.Tasks.Count);
        Assert.Equal("combined task", actual.Tasks[0].TagId);
        Assert.Null(actual.AutoScheduleFrequency);
        await UpdateSchedule(originalFrequency);
        actual = (await _definitions.ReadById(_definition.Id))!;
        Assert.Equal(query.Name, actual.Name);
        Assert.Equal(query.Comment, actual.Comment);
        Assert.Equal("combined task", actual.Tasks[0].TagId);
        await controller.UpdateMissionDefinitionById(
            _definition.Id,
            new UpdateMissionDefinitionQuery { Name = "task only", Tasks = [query.Tasks[0]] }
        );
        actual = (await _definitions.ReadById(_definition.Id))!;
        Assert.Equal("task only", actual.Name);
        Assert.Single(actual.Tasks);
        Assert.Equal(4, actual.AutoScheduleFrequency!.SchedulingTimesCETperWeek.Count);
    }

    [Fact]
    public async Task TaskOnlyPatchPreservesConcurrentNameCommentAndScheduleEdits()
    {
        var schedule = new Mock<IAutoScheduleService>(MockBehavior.Strict);
        var areas = new Mock<IInspectionAreaService>(MockBehavior.Strict);
        areas
            .Setup(s =>
                s.TryFindInspectionAreaForMissionTasks(
                    It.IsAny<List<TaskDefinition>>(),
                    _definition.InstallationCode
                )
            )
            .Returns(async () =>
            {
                using var scope = _factory.Services.CreateScope();
                var concurrentController =
                    ActivatorUtilities.CreateInstance<MissionDefinitionController>(
                        scope.ServiceProvider,
                        Worker(scope.ServiceProvider)
                    );
                var result = await concurrentController.UpdateMissionDefinitionById(
                    _definition.Id,
                    new UpdateMissionDefinitionQuery
                    {
                        Name = "Concurrent name",
                        Comment = "Concurrent comment",
                        SchedulingTimesCETperWeek = [],
                    }
                );
                Assert.NotNull(result.Value);
                return _definition.InspectionArea;
            });
        var controller = ActivatorUtilities.CreateInstance<MissionDefinitionController>(
            _scope.ServiceProvider,
            schedule.Object,
            areas.Object
        );
        await controller.UpdateMissionDefinitionById(
            _definition.Id,
            new UpdateMissionDefinitionQuery
            {
                Tasks =
                [
                    new TaskQuery
                    {
                        TagId = "Task edit",
                        AnalysisTypes = [],
                        SensorType = SensorType.Image,
                        RobotPose = new Pose(),
                        TargetPosition = new Position(),
                    },
                ],
            }
        );
        var actual = (await _definitions.ReadById(_definition.Id))!;
        Assert.Equal("Concurrent name", actual.Name);
        Assert.Equal("Concurrent comment", actual.Comment);
        Assert.Null(actual.AutoScheduleFrequency);
        Assert.Equal("Task edit", Assert.Single(actual.Tasks).TagId);
        schedule.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DispatchNotifiesOnlyAfterCommitAndBeforeCallingIsar()
    {
        var next = await Next();
        var events = new List<string>();
        _signals
            .Setup(s =>
                s.SendMessageAsync(
                    "Mission run created",
                    It.IsAny<Installation>(),
                    It.IsAny<MissionRunResponse>()
                )
            )
            .Returns(() =>
            {
                using var scope = _factory.Services.CreateScope();
                Assert.True(
                    scope
                        .ServiceProvider.GetRequiredService<FlotillaDbContext>()
                        .MissionRuns.Any(r => r.MissionId == _definition.Id)
                );
                events.Add("notified");
                return Task.CompletedTask;
            });
        _isar
            .Setup(s => s.ScheduleMission(It.IsAny<Robot>(), It.IsAny<MissionRun>()))
            .Callback(() => events.Add("isar"))
            .Returns(Task.CompletedTask);
        _clock.Now = next.ScheduledAt;
        await Dispatch(next);
        Assert.Equal(["notified", "isar"], events);
        Assert.Single(await _context.MissionRuns.ToListAsync(Token));
        Assert.Single((await Persisted()).Tasks);
        _isar.Verify(s => s.ScheduleMission(It.IsAny<Robot>(), It.IsAny<MissionRun>()), Times.Once);
    }

    [Fact]
    public async Task MissingRobotReportsFailureWithoutCreatingFutureOrIncompleteRun()
    {
        var next = await Next();
        await _context
            .Robots.Where(r => r.Id == _robot.Id)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.CurrentInspectionAreaId, (string?)null),
                Token
            );
        _clock.Now = next.ScheduledAt;
        await Dispatch(next);
        Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
        _signals.Verify(
            s =>
                s.ReportAutoScheduleToSignalR(
                    "AutoScheduleFail",
                    _definition.Name,
                    It.IsAny<string>(),
                    _definition.InstallationCode
                ),
            Times.Once
        );
        _isar.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ReadAndWriteAccessFilterDerivedOccurrencesAndDefinitions()
    {
        using var scope = _factory.Services.CreateScope();
        var roles = new Mock<IAccessRoleService>();
        roles.Setup(r => r.GetAllowedInstallationCodes(AccessMode.Read)).ReturnsAsync(["OTHER"]);
        roles.Setup(r => r.GetAllowedInstallationCodes(AccessMode.Write)).ReturnsAsync(["OTHER"]);
        var definitions = ActivatorUtilities.CreateInstance<MissionDefinitionService>(
            scope.ServiceProvider,
            roles.Object
        );
        var service = ActivatorUtilities.CreateInstance<AutoScheduleService>(
            scope.ServiceProvider,
            definitions,
            _clock,
            _registry,
            _jobs.Object
        );
        Assert.Empty(await service.ReadUpcoming(_definition.InstallationCode));
        Assert.Null(await definitions.ReadById(_definition.Id, accessMode: AccessMode.Write));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StoredMissionDispatchRequiresStoredMissionCapability(bool supported)
    {
        var schedule = _definition.AutoScheduleFrequency!.SchedulingTimesCETperWeek;
        await UpdateSchedule([]);
        _context.ChangeTracker.Clear();
        _definition = await _definitions.Create(
            new MissionDefinition
            {
                Name = "Stored mission",
                RobotMissionId = "DiagnosticRoutine",
                InstallationCode = _definition.InstallationCode,
                InspectionArea = _definition.InspectionArea,
                Tasks = [],
            }
        );
        _definition = await UpdateSchedule(schedule);
        var next = await Next();
        _context.ChangeTracker.Clear();
        _robot.RobotCapabilities = supported ? [RobotCapabilitiesEnum.stored_mission] : [];
        await _scope.ServiceProvider.GetRequiredService<IRobotService>().Update(_robot);
        _context.ChangeTracker.Clear();
        _clock.Now = next.ScheduledAt;
        await Dispatch(next);
        if (!supported)
        {
            Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
            _signals.Verify(
                s =>
                    s.ReportAutoScheduleToSignalR(
                        "AutoScheduleFail",
                        _definition.Name,
                        It.IsAny<string>(),
                        _definition.InstallationCode
                    ),
                Times.Once
            );
            _isar.VerifyNoOtherCalls();
            return;
        }
        var run = await Persisted();
        Assert.False(run.IsDeprecated);
        Assert.Equal("DiagnosticRoutine", run.RobotMissionId);
        Assert.Empty(run.Tasks);
        _isar.Verify(
            s => s.ScheduleMission(It.IsAny<Robot>(), It.Is<MissionRun>(r => r.Id == run.Id)),
            Times.Once
        );
    }

    [Fact]
    public async Task UnsupportedCapabilitiesNeverCreateRunOrSendSuccess()
    {
        var next = await Next();
        _context.ChangeTracker.Clear();
        _robot.RobotCapabilities = [RobotCapabilitiesEnum.take_image];
        await _scope.ServiceProvider.GetRequiredService<IRobotService>().Update(_robot);
        _context.ChangeTracker.Clear();
        var current = (await _definitions.ReadById(_definition.Id))!;
        current.Tasks[0].SensorType = SensorType.ThermalImage;
        await _definitions.Update(current);
        _signals.Invocations.Clear();
        _clock.Now = next.ScheduledAt;
        await Dispatch(next);
        Assert.Empty(await _context.MissionRuns.ToListAsync(Token));
        Assert.Empty(_signals.Invocations);
        _isar.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MigrationsPreserveDefinitionsRunsAndSkipUniqueness()
    {
        var next = await Next();
        var database = _scope.ServiceProvider.GetRequiredService<DatabaseUtilities>();
        var originalRunId = (
            await database.NewMissionRun(_definition, _robot, writeToDatabase: true)
        ).Id;
        var schedulingMigration = _context
            .Database.GetMigrations()
            .Single(m => m.EndsWith("_AddDatedAutoScheduling", StringComparison.Ordinal));
        var previous = _context
            .Database.GetMigrations()
            .TakeWhile(m => m != schedulingMigration)
            .Last();
        await _context.GetService<IMigrator>().MigrateAsync(previous, Token);
        const string legacyJobs = """{"23:00:00":"old-job"}""";
        await _context.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "MissionDefinitions" SET "AutoScheduleFrequency_AutoScheduledJobs" = {legacyJobs} WHERE "Id" = {_definition.Id}""",
            Token
        );
        await _context.Database.MigrateAsync(Token);
        var oldRun = await _context.MissionRuns.SingleAsync(Token);
        Assert.Equal(originalRunId, oldRun.Id);
        Assert.Equal(
            4,
            (await _definitions.ReadById(_definition.Id))!
                .AutoScheduleFrequency!
                .SchedulingTimesCETperWeek
                .Count
        );
        Assert.Empty(await _context.AutoScheduleSkips.ToListAsync(Token));
        var definition = await _context
            .MissionDefinitions.AsTracking()
            .SingleAsync(d => d.Id == _definition.Id, Token);
        var skip = new AutoScheduleSkip
        {
            MissionDefinition = definition,
            ScheduledAt = next.ScheduledAt,
        };
        _context.AutoScheduleSkips.Add(skip);
        await _context.SaveChangesAsync(Token);
        Assert.True(skip.Id > 0);
        var duplicate = new AutoScheduleSkip
        {
            MissionDefinition = definition,
            ScheduledAt = next.ScheduledAt.AddTicks(9),
        };
        _context.AutoScheduleSkips.Add(duplicate);
        await Assert.ThrowsAsync<DbUpdateException>(() => _context.SaveChangesAsync(Token));
        _context.ChangeTracker.Clear();
        var another = new AutoScheduleSkip
        {
            MissionDefinition = await _context
                .MissionDefinitions.AsTracking()
                .SingleAsync(d => d.Id == _definition.Id, Token),
            ScheduledAt = next.ScheduledAt.AddMicroseconds(1),
        };
        _context.AutoScheduleSkips.Add(another);
        await _context.SaveChangesAsync(Token);
        Assert.True(another.Id > 0);
        Assert.NotEqual(skip.Id, another.Id);
    }
}
