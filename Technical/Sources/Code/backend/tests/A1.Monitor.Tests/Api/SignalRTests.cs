using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using A1.Monitor.Core.Live;
using A1.Monitor.Infrastructure.Services;
using A1.Monitor.Tests.Support;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace A1.Monitor.Tests.Api;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests that the live events reach a browser through the SignalR hub with the documented names
/// and payloads: sample, alarm, connectionState, modeChanged, configChanged and error.
/// </summary>
/// <remarks>
/// A real hub connection is made to the in-memory backend with the long-polling transport, which
/// works with the test server. Events are collected in a channel so a test can wait for them.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class SignalRTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private ApiFactory _factory = null!;
    private HttpClient _client = null!;
    private HubConnection _hub = null!;
    private Channel<(string Name, JsonElement Payload)> _events = null!;

    /// <summary>Starts the backend and connects a hub client that records every event.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestInitialize]
    public async Task Setup()
    {
        _factory = new ApiFactory();
        _client = _factory.CreateClient();
        _events = Channel.CreateUnbounded<(string, JsonElement)>();

        _hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "hubs/monitor"), options =>
            {
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        foreach (var name in new[] { "sample", "alarm", "connectionState", "modeChanged", "configChanged", "error" })
        {
            var eventName = name;
            _hub.On<JsonElement>(eventName, payload => _events.Writer.TryWrite((eventName, payload.Clone())));
        }

        await _hub.StartAsync();
    }

    /// <summary>Stops the client and the backend.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestCleanup]
    public async Task Cleanup()
    {
        await _hub.DisposeAsync();
        _client.Dispose();
        _factory.Dispose();
    }

    /// <summary>
    /// Waits for the next hub event with the given name. Other events that arrive first are dropped.
    /// </summary>
    /// <returns>The payload of the event.</returns>
    /// <param name="name">The name of the event, for example "sample".</param>
    /// <Exceptions>OperationCanceledException when the event does not arrive within five seconds. TimeoutException when the event list is closed first.</Exceptions>
    private async Task<JsonElement> Next(string name)
    {
        using var timeout = new CancellationTokenSource(Wait);
        while (await _events.Reader.WaitToReadAsync(timeout.Token))
        {
            while (_events.Reader.TryRead(out var item))
            {
                if (item.Name == name)
                {
                    return item.Payload;
                }
            }
        }

        throw new TimeoutException($"No '{name}' event arrived.");
    }

    /// <summary>
    /// Sends a POST request with an optional JSON body.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="url">The path to request.</param>
    /// <param name="body">The object to send as JSON, or null for no body.</param>
    /// <Exceptions>AssertFailedException when the backend does not answer with a success code.</Exceptions>
    private async Task Post(string url, object? body = null)
    {
        var response = await _client.PostAsync(url, body is null ? null : JsonContent.Create(body, options: Json));
        Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// Sends a PUT request with a JSON body.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="url">The path to request.</param>
    /// <param name="body">The object to send as JSON.</param>
    /// <Exceptions>AssertFailedException when the backend does not answer with a success code.</Exceptions>
    private async Task Put(string url, object body)
    {
        var response = await _client.PutAsJsonAsync(url, body, Json);
        Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>Connecting sends the connection states and the device's real mode.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connecting_SendsStateAndMode()
    {
        await Post("/api/connection/connect", new { portName = "COM15" });

        var connecting = await Next("connectionState");
        var connected = await Next("connectionState");
        var mode = await Next("modeChanged");

        Assert.AreEqual("Connecting", connecting.GetProperty("state").GetString());
        Assert.AreEqual("Connected", connected.GetProperty("state").GetString());
        Assert.AreEqual("Runtime", connected.GetProperty("mode").GetString());
        Assert.AreEqual("Runtime", mode.GetProperty("mode").GetString());
    }

    /// <summary>A reading is pushed as a sample event with the flags.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task AReading_IsPushedAsASample()
    {
        await Post("/api/connection/connect", new { portName = "COM15" });
        await Next("modeChanged");

        var acquisition = _factory.Services.GetRequiredService<AcquisitionService>();
        Assert.IsTrue(await acquisition.PollOnceAsync());
        var sample = await Next("sample");

        Assert.AreEqual("Runtime", sample.GetProperty("mode").GetString());
        Assert.IsTrue(sample.GetProperty("temperatureInRange").GetBoolean());
        Assert.IsTrue(sample.GetProperty("pressureInRange").GetBoolean());
        Assert.AreEqual(21.0, sample.GetProperty("tempLow").GetDouble());
        StringAssert.EndsWith(sample.GetProperty("timestampUtc").GetString()!, "Z");
    }

    /// <summary>An alarm start and end are pushed with the kind and the alarm record.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task AnAlarm_IsPushedWhenItStartsAndEnds()
    {
        await Post("/api/connection/connect", new { portName = "COM15" });
        await Put("/api/mode", new { mode = "Simulation" });
        var acquisition = _factory.Services.GetRequiredService<AcquisitionService>();

        await Post("/api/simulation/input", new { temperature = 10, pressure = 650 });
        await acquisition.PollOnceAsync();
        var started = await Next("alarm");
        await Post("/api/simulation/input", new { temperature = 25, pressure = 650 });
        await acquisition.PollOnceAsync();
        var ended = await Next("alarm");

        Assert.AreEqual("Started", started.GetProperty("kind").GetString());
        Assert.AreEqual("Temperature", started.GetProperty("alarm").GetProperty("quantity").GetString());
        Assert.AreEqual("Low", started.GetProperty("alarm").GetProperty("type").GetString());
        Assert.AreEqual(10.0, started.GetProperty("alarm").GetProperty("value").GetDouble());
        Assert.AreEqual(21.0, started.GetProperty("alarm").GetProperty("limit").GetDouble());
        Assert.AreEqual("Ended", ended.GetProperty("kind").GetString());
        Assert.AreNotEqual(JsonValueKind.Null, ended.GetProperty("alarm").GetProperty("endUtc").ValueKind);
    }

    /// <summary>A mode change is announced.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task AModeChange_IsAnnounced()
    {
        await Post("/api/connection/connect", new { portName = "COM15" });
        await Next("modeChanged");

        await Put("/api/mode", new { mode = "Simulation" });
        var mode = await Next("modeChanged");

        Assert.AreEqual("Simulation", mode.GetProperty("mode").GetString());
    }

    /// <summary>A settings change is announced with the new settings, so every open page stays in step.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ASettingsChange_IsAnnounced()
    {
        await Put("/api/settings/thresholds", new { temperature = new { low = 20, high = 30 }, pressure = new { low = 400, high = 900 } });
        var config = await Next("configChanged");

        Assert.AreEqual(30.0, config.GetProperty("temperature").GetProperty("high").GetDouble());
        Assert.AreEqual(400.0, config.GetProperty("pressure").GetProperty("low").GetDouble());

        await Post("/api/settings/reset");
        var reset = await Next("configChanged");
        Assert.AreEqual(29.0, reset.GetProperty("temperature").GetProperty("high").GetDouble());
    }

    /// <summary>A disconnect is announced.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ADisconnect_IsAnnounced()
    {
        await Post("/api/connection/connect", new { portName = "COM15" });
        await Next("modeChanged");

        await Post("/api/connection/disconnect");
        JsonElement status;
        do
        {
            status = await Next("connectionState");
        }
        while (status.GetProperty("state").GetString() != "Disconnected");

        Assert.AreEqual("Disconnected", status.GetProperty("state").GetString());
    }

    /// <summary>A message for the user is pushed with its level (for example the database warning).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ANotice_IsPushedWithItsLevel()
    {
        var notifier = _factory.Services.GetRequiredService<ILiveNotifier>();

        await notifier.ErrorAsync(NoticeLevel.Warning, "The database is not available.");
        var notice = await Next("error");

        Assert.AreEqual("Warning", notice.GetProperty("level").GetString());
        Assert.AreEqual("The database is not available.", notice.GetProperty("message").GetString());
    }
}
