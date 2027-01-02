using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.InProcess;
using TrStudio.Models.Contracts;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>A closed engine is closed: nothing of it opens the library afterwards (REQ-NFR-026). Found by a test that cleared its folder and failed.</summary>
public class EngineCloseTests
{
    [Fact(DisplayName = "REQ-NFR-026 after the engine is closed nothing opens or makes a file in its library folder")]
    public async Task NothingIsOpenedAfterTheClose()
    {
        for (var vRound = 0; vRound < 40; vRound++)
        {
            var vFolder = DesktopEngine.NewFolder();
            var vHost = EngineHost.Create(new EngineHostOptions { DataFolder = vFolder, KeyProtector = new CountingKeyProtector(), StartWorkers = false });
            Assert.True(await vHost.StartAsync());
            await vHost.DisposeAsync();

            Directory.Delete(vFolder, true);
            await Task.Delay(25);

            Assert.False(Directory.Exists(vFolder), $"Round {vRound}: the folder is there again.");
        }
    }

    [Fact(DisplayName = "REQ-NFR-026 a server check that still waits when the engine is closed is stopped, and it opens the library no more")]
    public async Task TheStartCheckEndsWithTheEngine()
    {
        // A server that takes the question and does not answer until it is told to.
        using var vServer = new TcpListener(IPAddress.Loopback, 0);
        vServer.Start();
        var vAddress = $"http://127.0.0.1:{((IPEndPoint)vServer.LocalEndpoint).Port}";
        var vFolder = DesktopEngine.NewFolder();
        var vFirst = EngineHost.Create(new EngineHostOptions { DataFolder = vFolder, KeyProtector = new CountingKeyProtector(), StartWorkers = false });
        Assert.True(await vFirst.StartAsync());
        Assert.True((await vFirst.Services.GetRequiredService<IComfyServerStore>().SaveAsync(new ComfyServerSaveRequest { Name = "Slow", Address = vAddress })).Saved);
        await vFirst.DisposeAsync();

        CountingLibrary? vLibrary = null;
        var vHost = EngineHost.Create(new EngineHostOptions
        {
            DataFolder = vFolder, KeyProtector = new CountingKeyProtector(), StartWorkers = false,
            ConfigureServices = aServices => aServices.AddSingleton<IDbConnectionFactory>(aProvider => vLibrary = new CountingLibrary(new DbConnectionFactory(aProvider.GetRequiredService<IConfiguration>()))),
        });
        Assert.True(await vHost.StartAsync());
        using var vAsked = await vServer.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await vHost.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15));

        var vOpened = vLibrary!.Opened;
        Assert.True(vOpened > 0);

        // Now the server lets go; whoever still waited for it would note the answer in the library.
        vAsked.Close();
        vServer.Stop();
        await Task.Delay(1500);
        Assert.Equal(vOpened, vLibrary.Opened);
        Directory.Delete(vFolder, true);
    }

    [Fact(DisplayName = "REQ-NFR-026 everything is told at once to end, and the close is over in the time the app gives it, whatever does not end")]
    public async Task TheCloseHasOneLimit()
    {
        var vFolder = DesktopEngine.NewFolder();
        var vStubborn = Enumerable.Range(0, 4).Select(_ => new Stubborn()).ToArray();
        var vHost = EngineHost.Create(new EngineHostOptions
        {
            DataFolder = vFolder, KeyProtector = new CountingKeyProtector(), StartWorkers = false,
            ConfigureServices = aServices => Array.ForEach(vStubborn, aOne => aServices.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(aOne)),
        });
        Assert.True(await vHost.StartAsync());
        var vClock = System.Diagnostics.Stopwatch.StartNew();
        await vHost.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(vClock.Elapsed < EngineHost.CloseTime, $"The close took {vClock.Elapsed.TotalSeconds:0.0} s.");
        Assert.All(vStubborn, aOne => Assert.True(aOne.WasAsked && aOne.Limit.IsCancellationRequested));

        // The app waits exactly as long as the engine counts on.
        Assert.Contains(".Wait(EngineHost.CloseTime)", File.ReadAllText(Path.Combine(TrStudio.Tests.Unit.Venice.RepoPaths.Root, "src", "TrStudio", "MauiProgram.cs")), StringComparison.Ordinal);
        Directory.Delete(vFolder, true);
    }

    /// <summary>TEST ONLY: a part of the engine that does not end when it is asked to.</summary>
    private sealed class Stubborn : Microsoft.Extensions.Hosting.IHostedService
    {
        public bool WasAsked { get; private set; }

        public CancellationToken Limit { get; private set; }

        public Task StartAsync(CancellationToken aCancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken aCancellationToken)
        {
            (WasAsked, Limit) = (true, aCancellationToken);
            return Task.Delay(Timeout.Infinite, CancellationToken.None);
        }
    }

    private sealed class CountingLibrary(DbConnectionFactory aLibrary) : IDbConnectionFactory
    {
        private int objOpened;

        public int Opened => Volatile.Read(ref objOpened);

        public Task<System.Data.IDbConnection> CreateOpenConnectionAsync(CancellationToken aCancellationToken = default)
        {
            Interlocked.Increment(ref objOpened);
            return aLibrary.CreateOpenConnectionAsync(aCancellationToken);
        }
    }

    [Fact(DisplayName = "REQ-NFR-026 whoever asks for the library after the engine is closed gets an error and makes no file")]
    public async Task NobodyOpensTheLibraryAfterTheClose()
    {
        var vFolder = DesktopEngine.NewFolder();
        var vHost = EngineHost.Create(new EngineHostOptions { DataFolder = vFolder, KeyProtector = new CountingKeyProtector(), StartWorkers = false });
        Assert.True(await vHost.StartAsync());
        var vLibrary = vHost.Services.GetRequiredService<IDbConnectionFactory>();
        var vChat = vHost.Services.GetRequiredService<TrStudio.Engine.Domain.Chat.ChatStore>();
        await vChat.GetSessionsAsync(null, "somebody", CancellationToken.None);
        await vHost.DisposeAsync();

        // No connection is kept open either: the files can be exchanged now.
        Assert.Empty(Directory.GetFiles(vFolder, "*.db-wal"));
        foreach (var vFile in Directory.GetFiles(vFolder, "*.db*"))
        {
            File.Delete(vFile);
        }

        await Assert.ThrowsAsync<ObjectDisposedException>(() => vLibrary.CreateOpenConnectionAsync());
        await Assert.ThrowsAsync<ObjectDisposedException>(() => vChat.GetSessionsAsync(null, "somebody", CancellationToken.None));
        Assert.Empty(Directory.GetFiles(vFolder, "*.db*"));
        Directory.Delete(vFolder, true);
    }

    [Fact(DisplayName = "REQ-NFR-026 a write that is under way when the engine is closed is finished, and another engine opens the same library meanwhile")]
    public async Task ABegunWriteIsFinished()
    {
        var vFolder = DesktopEngine.NewFolder();
        EngineHost NewHost() => EngineHost.Create(new EngineHostOptions { DataFolder = vFolder, KeyProtector = new CountingKeyProtector(), StartWorkers = false });
        var vHost = NewHost();
        Assert.True(await vHost.StartAsync());
        var vWriting = await vHost.Services.GetRequiredService<IDbConnectionFactory>().CreateOpenConnectionAsync();
        Run(vWriting, "CREATE TABLE \"LateWrite\" (\"Text\" TEXT); BEGIN; INSERT INTO \"LateWrite\" VALUES ('first');");
        await vHost.DisposeAsync();
        Run(vWriting, "INSERT INTO \"LateWrite\" VALUES ('second'); COMMIT;");

        var vNext = NewHost();
        Assert.True(await vNext.StartAsync());
        using (var vReading = await vNext.Services.GetRequiredService<IDbConnectionFactory>().CreateOpenConnectionAsync())
        {
            Assert.Equal(2L, Run(vReading, "SELECT COUNT(*) FROM \"LateWrite\";"));
        }

        vWriting.Dispose();
        await vNext.DisposeAsync();
        Assert.Empty(Directory.GetFiles(vFolder, "*.db-wal"));
        Directory.Delete(vFolder, true);
    }

    [Fact(DisplayName = "REQ-NFR-026 the close waits shortly for a connection that is still at work, so that the library is left in one file")]
    public async Task TheCloseWaitsForWhatIsOut()
    {
        var vFolder = DesktopEngine.NewFolder();
        var vHost = EngineHost.Create(new EngineHostOptions { DataFolder = vFolder, KeyProtector = new CountingKeyProtector(), StartWorkers = false });
        Assert.True(await vHost.StartAsync());
        var vAtWork = await vHost.Services.GetRequiredService<IDbConnectionFactory>().CreateOpenConnectionAsync();
        Run(vAtWork, "CREATE TABLE \"LateWrite\" (\"Text\" TEXT); INSERT INTO \"LateWrite\" VALUES ('first');");
        var vEnds = Task.Run(async () =>
        {
            await Task.Delay(250);
            vAtWork.Dispose();
        });
        await vHost.DisposeAsync();
        Assert.True(vEnds.IsCompleted);
        Assert.Empty(Directory.GetFiles(vFolder, "*.db-wal"));
        await vEnds;
        Directory.Delete(vFolder, true);
    }

    private static object? Run(System.Data.IDbConnection aConnection, string aSql)
    {
        using var vCommand = aConnection.CreateCommand();
        vCommand.CommandText = aSql;
        return vCommand.ExecuteScalar();
    }
}
