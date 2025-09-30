
using CommandPlayer.Application.Contracts;
using CommandPlayer.Application.Services;
using CommandPlayer.Infrastructure.State;
using Microsoft.Extensions.Logging.Abstractions;


file sealed class RepoEmpty : ICommandsRepository
{
    public Task<IReadOnlyList<string>> LoadCommandsAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
}

file sealed class RepoLeft : ICommandsRepository
{
    public Task<IReadOnlyList<string>> LoadCommandsAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<string>>(new[] { "left" });
}

file sealed class RepoUnknown : ICommandsRepository
{
    public Task<IReadOnlyList<string>> LoadCommandsAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<string>>(new[] { "???" });
}

file sealed class Handler : ICommandHandler
{
    public string Command { get; }
    public Handler(string cmd) => Command = cmd;
    public Task ExecuteAsync(string command, CancellationToken ct) => Task.CompletedTask;
}

public class CommandPlayerServiceTests
{
    private static CommandPlayerService Create(
        ICommandsRepository repo,
        IRuntimeStateStore? store = null,
        params string[] handled)
    {
        var handlers = handled.Select(c => (ICommandHandler)new Handler(c)).ToArray();
        var resolver = new CommandHandlerResolver(handlers);
        var s = store ?? new InMemoryRuntimeStateStore();
        var svc = new CommandPlayerService(
            NullLogger<CommandPlayerService>.Instance,
            repo,
            resolver,
            s);
        return svc;
    }

    // --- Успешные сценарии ---

    [Fact]
    public async Task Start_WithEmptyQueue_CompletesImmediately()
    {
        var store = new InMemoryRuntimeStateStore();
        store.Update(cassetteInserted: true);
        var svc = Create(new RepoEmpty(), store);

        Assert.True(await svc.TryStartAsync());
        // Очередь пустая -> Tick сразу "Completed -> Resetting -> Idle"
        await svc.TickAsync(default);

        var snap = svc.GetSnapshot();
        Assert.Equal("Idle", snap.State);
        Assert.Equal(0, snap.Total);
        Assert.DoesNotContain("emergency", (snap.ActiveErrors ?? Array.Empty<string>()));
    }

    [Fact]
    public async Task Pause_Then_Resume_ClearsPausedRequested()
    {
        var store = new InMemoryRuntimeStateStore();
        store.Update(cassetteInserted: true);
        var svc = Create(new RepoLeft(), store, "left");

        Assert.True(await svc.TryStartAsync());
        svc.Pause();
        Assert.Equal("Paused", svc.GetSnapshot().State);

        // TryResume должен сам снять pausedRequested прежде чем валидировать
        Assert.True(svc.TryResume());
        Assert.Equal("Running", svc.GetSnapshot().State);

        // Сброс через Completed (1 команда: один тик выполнится сразу)
        await svc.TickAsync(default); // execute "left"
        await svc.TickAsync(default); // now pos >= total -> Completed -> Resetting -> Idle
        Assert.Equal("Idle", svc.GetSnapshot().State);

        // PausedRequested должен быть снят в Resetting
        var plant = store.Get();
        Assert.False(plant.PausedRequested);
    }

    // --- Краевые и аварийные ---

    [Fact]
    public async Task Start_Blocked_WhenCassetteMissing()
    {
        var store = new InMemoryRuntimeStateStore();
        store.Update(cassetteInserted: false);
        var svc = Create(new RepoLeft(), store, "left");

        var ok = await svc.TryStartAsync();
        Assert.False(ok);
        var snap = svc.GetSnapshot();
        Assert.Contains("cassette", string.Join(" ", snap.LastError));
    }

    [Fact]
    public async Task Emergency_Aggregated_DoubleToggle_NoCrash_And_ExitWhenAllCleared()
    {
        var store = new InMemoryRuntimeStateStore();
        store.Update(cassetteInserted: true);
        var svc = Create(new RepoLeft(), store, "left");

        Assert.True(await svc.TryStartAsync());
        // 1) emergency button ON -> Emergency
        store.Update(emergencyButton: true);
        Assert.Equal("Emergency", svc.GetSnapshot().State);

        // 2) serial port error ON (второй источник) -> остаёмся в Emergency, исключений нет
        store.Update(serialPortError: true);
        Assert.Equal("Emergency", svc.GetSnapshot().State);

        // 3) отпускаем кнопку, но serial error ещё активен -> всё ещё Emergency
        store.Update(emergencyButton: false);
        Assert.Equal("Emergency", svc.GetSnapshot().State);

        // 4) снимаем и serial error -> EmergencyOff -> Resetting -> Idle
        store.Update(serialPortError: false);
        Assert.Equal("Idle", svc.GetSnapshot().State);
    }

    [Fact]
    public async Task SafetyDoor_Or_Sensors_Cause_Pause_With_All_Warnings_Listed()
    {
        var store = new InMemoryRuntimeStateStore();
        store.Update(cassetteInserted: true, sensor1: 5, sensor2: 5, sensor3: 5);
        var svc = Create(new RepoLeft(), store, "left");

        Assert.True(await svc.TryStartAsync());
        // Открыли дверь -> Paused
        store.Update(safetyDoorOpen: true);
        Assert.Equal("Paused", svc.GetSnapshot().State);

        // Добавим падение сенсоров: S1<=4, S2<=3, S3<=2 -> все три warning должны присутствовать
        store.Update(sensor1: 4, sensor2: 3, sensor3: 2);
        var snap = svc.GetSnapshot();
        Assert.Equal("Paused", snap.State);
        Assert.Contains("sensor1=4 (≤4)", snap.Warnings);
        Assert.Contains("sensor2=3 (≤3)", snap.Warnings);
        Assert.Contains("sensor3=2 (≤2)", snap.Warnings);
    }

    [Fact]
    public async Task Resume_Blocked_When_PauseReasonsRemain()
    {
        var store = new InMemoryRuntimeStateStore();
        store.Update(cassetteInserted: true);
        var svc = Create(new RepoLeft(), store, "left");

        Assert.True(await svc.TryStartAsync());
        // Ставим паузу пользователем
        svc.Pause();
        Assert.Equal("Paused", svc.GetSnapshot().State);

        // Открываем дверь (доп. причина паузы)
        store.Update(safetyDoorOpen: true);

        // Пытаемся резюмировать — должно быть заблокировано
        var ok = svc.TryResume();
        Assert.False(ok);
        Assert.Equal("Paused", svc.GetSnapshot().State);

        // Закрываем дверь -> теперь Resume должен пройти
        store.Update(safetyDoorOpen: false);
        ok = svc.TryResume();
        Assert.True(ok);
        Assert.Equal("Running", svc.GetSnapshot().State);
    }

    [Fact]
    public async Task CommandError_GoesTo_Error_Then_Informed_Resets_To_Idle()
    {
        var store = new InMemoryRuntimeStateStore();
        store.Update(cassetteInserted: true);
        var svc = Create(new RepoUnknown(), store /* нет хендлера под '???' */);

        Assert.True(await svc.TryStartAsync());

        // Первый тик встретит неизвестную команду -> Error
        await svc.TickAsync(default);
        var snap = svc.GetSnapshot();
        Assert.Equal("Error", snap.State);
        Assert.Contains(snap.ActiveErrors, x => x.Contains("Unknown command", StringComparison.OrdinalIgnoreCase));

        // Подтверждаем
        svc.AcknowledgeError();

        // Сразу уходим в Resetting -> Idle
        Assert.Equal("Idle", svc.GetSnapshot().State);
        Assert.Equal(0, svc.GetSnapshot().Total);
    }

    [Fact]
    public void Toggles_In_Idle_DoNotChange_State_But_Block_Start()
    {
        var store = new InMemoryRuntimeStateStore();
        store.Update(cassetteInserted: true);
        var svc = Create(new RepoLeft(), store, "left");

        // В Idle включаем safetyDoor и emergency -> состояние не меняется
        store.Update(safetyDoorOpen: true);
        store.Update(emergencyButton: true);
        Assert.Equal("Idle", svc.GetSnapshot().State);

        // Но старт должен блокироваться
        var ok = svc.TryStartAsync().GetAwaiter().GetResult();
        Assert.False(ok);
        var snap = svc.GetSnapshot();
        Assert.Contains("emergency", string.Join(";", snap.ActiveErrors));
    }

    [Fact]
    public async Task Resetting_Clears_PausedRequested_After_EmergencyOff()
    {
        var store = new InMemoryRuntimeStateStore();
        store.Update(cassetteInserted: true);
        var svc = Create(new RepoLeft(), store, "left");

        Assert.True(await svc.TryStartAsync());
        // Поставили паузу
        svc.Pause();
        Assert.Equal("Paused", svc.GetSnapshot().State);

        // Авария
        store.Update(emergencyButton: true);
        Assert.Equal("Emergency", svc.GetSnapshot().State);

        // Сняли аварию -> Resetting должен очистить pausedRequested
        store.Update(emergencyButton: false);
        Assert.Equal("Idle", svc.GetSnapshot().State);
        Assert.False(store.Get().PausedRequested);
    }

    [Fact]
    public async Task Double_EmergencyOn_From_Second_Source_DoesNotThrow_And_Stays_Emergency()
    {
        var store = new InMemoryRuntimeStateStore();
        store.Update(cassetteInserted: true);
        var svc = Create(new RepoLeft(), store, "left");

        Assert.True(await svc.TryStartAsync());

        var ex = Record.Exception(() =>
        {
            store.Update(emergencyButton: true);   // -> Emergency
            store.Update(serialPortError: true);   // второй источник
        });

        Assert.Null(ex);
        Assert.Equal("Emergency", svc.GetSnapshot().State);
    }
}
