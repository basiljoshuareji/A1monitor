using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Services;
using A1.Monitor.Tests.Support;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace A1.Monitor.Tests.Api;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// API contract tests: routes, status codes, JSON shapes and friendly errors.
/// </summary>
/// <remarks>
/// Each test starts its own backend in memory (see ApiFactory). A reading is taken by calling the
/// acquisition service directly, because the loop is switched off in tests. Error answers must be
/// problem-details JSON with plain words and no stack trace (NFR-REL-01).
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class ApiTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private ApiFactory _factory = null!;
    private HttpClient _client = null!;

    /// <summary>Starts a fresh backend and client.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestInitialize]
    public void Setup()
    {
        _factory = new ApiFactory();
        _client = _factory.CreateClient();
    }

    /// <summary>Stops the backend.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestCleanup]
    public void Cleanup()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    /// <summary>
    /// Sends a GET request and reads the JSON answer.
    /// </summary>
    /// <returns>The JSON body, or an empty element when the answer has no body.</returns>
    /// <param name="url">The path to request, for example "/api/health".</param>
    /// <param name="expected">The status code that the answer must have.</param>
    /// <Exceptions>AssertFailedException when the status code is not the expected one.</Exceptions>
    private async Task<JsonElement> GetJson(string url, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await _client.GetAsync(url);
        return await ReadJson(response, expected);
    }

    /// <summary>
    /// Sends a request, with an optional JSON body, and returns the raw answer.
    /// </summary>
    /// <returns>The response from the backend.</returns>
    /// <param name="method">The HTTP method to use.</param>
    /// <param name="url">The path to request.</param>
    /// <param name="body">The object to send as JSON, or null for no body.</param>
    /// <Exceptions>None.</Exceptions>
    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return await _client.SendAsync(request);
    }

    /// <summary>
    /// Checks the status code of an answer and reads its JSON body.
    /// </summary>
    /// <returns>The JSON body, or an empty element when the answer has no body.</returns>
    /// <param name="response">The answer from the backend.</param>
    /// <param name="expected">The status code that the answer must have.</param>
    /// <Exceptions>AssertFailedException when the status code is not the expected one.</Exceptions>
    private static async Task<JsonElement> ReadJson(HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(expected, response.StatusCode, text);
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    /// <summary>
    /// Checks the shape of a friendly error and that nothing technical leaks out.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="problem">The problem-details JSON from the backend.</param>
    /// <param name="status">The status that the problem must carry.</param>
    /// <Exceptions>AssertFailedException when a field is missing or the text contains technical words.</Exceptions>
    private static void AssertFriendlyProblem(JsonElement problem, int status)
    {
        Assert.AreEqual(status, problem.GetProperty("status").GetInt32());
        Assert.IsFalse(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        var detail = problem.GetProperty("detail").GetString()!;
        Assert.IsFalse(string.IsNullOrWhiteSpace(detail));
        var all = problem.GetRawText();
        foreach (var forbidden in new[] { "   at ", "StackTrace", "System.", "A1.Monitor.", "Exception", "JSON", "$." })
        {
            Assert.IsFalse(all.Contains(forbidden, StringComparison.Ordinal), $"The error text must not contain '{forbidden}': {all}");
        }
    }

    /// <summary>
    /// Connects to port COM15 through the API.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>AssertFailedException when the backend does not answer with 200.</Exceptions>
    private async Task ConnectAsync()
    {
        var response = await Send(HttpMethod.Post, "/api/connection/connect", new { portName = "COM15" });
        await ReadJson(response, HttpStatusCode.OK);
    }

    /// <summary>
    /// Runs one acquisition cycle by hand, because the loop is switched off in tests.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>AssertFailedException when the cycle does not take a reading.</Exceptions>
    private async Task TakeReadingAsync()
    {
        var acquisition = _factory.Services.GetRequiredService<AcquisitionService>();
        Assert.IsTrue(await acquisition.PollOnceAsync());
    }

    /// <summary>Health reports that the backend runs, the database state and the device type.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Health_ReportsTheBackend()
    {
        var health = await GetJson("/api/health");

        Assert.AreEqual("running", health.GetProperty("status").GetString());
        Assert.AreEqual("available", health.GetProperty("database").GetString());
        Assert.AreEqual("SerialPort", health.GetProperty("device").GetString());
        StringAssert.EndsWith(health.GetProperty("settingsFile").GetString()!, "settings.json");
    }

    /// <summary>The port list comes from the port lister (FR-CONN-01).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Ports_AreListed()
    {
        var ports = await GetJson("/api/connection/ports");

        CollectionAssert.AreEqual(
            new[] { "COM1", "COM14", "COM15" },
            ports.EnumerateArray().Select(p => p.GetString()).ToArray());
    }

    /// <summary>Before connecting, the state is Disconnected with no mode.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task State_BeforeConnecting_IsDisconnected()
    {
        var state = await GetJson("/api/connection/state");

        Assert.AreEqual("Disconnected", state.GetProperty("state").GetString());
        Assert.AreEqual("Unknown", state.GetProperty("mode").GetString());
    }

    /// <summary>Connecting returns the state and the device's real mode, and the parameters are remembered.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_ReturnsTheStatusAndRemembersThePort()
    {
        var response = await Send(HttpMethod.Post, "/api/connection/connect", new { portName = "COM15", baudRate = 9600, parity = "None", stopBits = "One" });
        var status = await ReadJson(response, HttpStatusCode.OK);

        Assert.AreEqual("Connected", status.GetProperty("state").GetString());
        Assert.AreEqual("Runtime", status.GetProperty("mode").GetString());
        Assert.AreEqual("COM15", status.GetProperty("portName").GetString());
        var settings = await GetJson("/api/settings");
        Assert.AreEqual("COM15", settings.GetProperty("settings").GetProperty("connection").GetProperty("portName").GetString());
    }

    /// <summary>Connecting with no body uses the saved parameters.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_WithoutABody_UsesTheSavedParameters()
    {
        var response = await _client.PostAsync("/api/connection/connect", content: null);

        await ReadJson(response, HttpStatusCode.OK);
    }

    /// <summary>A second connect is a conflict with a friendly message.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_WhenAlreadyConnected_IsAConflict()
    {
        await ConnectAsync();

        var problem = await ReadJson(await Send(HttpMethod.Post, "/api/connection/connect", new { portName = "COM15" }), HttpStatusCode.Conflict);

        AssertFriendlyProblem(problem, 409);
        Assert.AreEqual("The device is already connected.", problem.GetProperty("detail").GetString());
    }

    /// <summary>Bad serial parameters give 400 with plain messages.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_WithABadBaudRate_IsRefused()
    {
        var problem = await ReadJson(await Send(HttpMethod.Post, "/api/connection/connect", new { portName = "COM15", baudRate = 0 }), HttpStatusCode.BadRequest);

        AssertFriendlyProblem(problem, 400);
        Assert.AreEqual("The baud rate must be a positive number.", problem.GetProperty("errors")[0].GetString());
    }

    /// <summary>Disconnecting works, and repeating it is harmless (FR-CONN-03).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Disconnect_ReleasesTheDevice()
    {
        await ConnectAsync();

        var first = await ReadJson(await Send(HttpMethod.Post, "/api/connection/disconnect"), HttpStatusCode.OK);
        var second = await ReadJson(await Send(HttpMethod.Post, "/api/connection/disconnect"), HttpStatusCode.OK);

        Assert.AreEqual("Disconnected", first.GetProperty("state").GetString());
        Assert.AreEqual("Disconnected", second.GetProperty("state").GetString());
    }

    /// <summary>Changing the mode needs a connection.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Mode_WhenNotConnected_IsAConflict()
    {
        var problem = await ReadJson(await Send(HttpMethod.Put, "/api/mode", new { mode = "Simulation" }), HttpStatusCode.Conflict);

        AssertFriendlyProblem(problem, 409);
        StringAssert.Contains(problem.GetProperty("detail").GetString()!, "connect");
    }

    /// <summary>The mode is set on the device and the confirmed mode is returned (FR-MODE-01).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Mode_IsSetAndConfirmed()
    {
        await ConnectAsync();

        var status = await ReadJson(await Send(HttpMethod.Put, "/api/mode", new { mode = "Simulation" }), HttpStatusCode.OK);

        Assert.AreEqual("Simulation", status.GetProperty("mode").GetString());
        Assert.AreEqual("Simulation", (await GetJson("/api/connection/state")).GetProperty("mode").GetString());
    }

    /// <summary>Calibration and unknown modes cannot be set, and the error is plain.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="body">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("{\"mode\":\"Calibration\"}")]
    [DataRow("{\"mode\":\"Unknown\"}")]
    [DataRow("{\"mode\":\"Banana\"}")]
    [DataRow("{}")]
    [DataRow("not json at all")]
    public async Task Mode_OtherValues_AreRefused(string body)
    {
        await ConnectAsync();
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/mode") { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

        var response = await _client.SendAsync(request);
        var problem = await ReadJson(response, HttpStatusCode.BadRequest);

        AssertFriendlyProblem(problem, 400);
    }

    /// <summary>The settings start with the defaults and no warning.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Settings_StartWithTheDefaults()
    {
        var response = await GetJson("/api/settings");
        var settings = response.GetProperty("settings");

        Assert.AreEqual(JsonValueKind.Null, response.GetProperty("warning").ValueKind);
        Assert.AreEqual(1, settings.GetProperty("acquisitionRateSeconds").GetInt32());
        Assert.AreEqual(15.0, settings.GetProperty("temperature").GetProperty("low").GetDouble());
        Assert.AreEqual(1100.0, settings.GetProperty("pressure").GetProperty("high").GetDouble());
        Assert.AreEqual("Runtime", settings.GetProperty("mode").GetString());
        Assert.AreEqual(60, settings.GetProperty("display").GetProperty("temperatureWindowMinutes").GetInt32());
        Assert.AreEqual(60, settings.GetProperty("display").GetProperty("pressureWindowMinutes").GetInt32());
    }

    /// <summary>The settings answer carries the limits, so the UI never repeats them.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Settings_CarryTheLimitsForTheUi()
    {
        var limits = (await GetJson("/api/settings")).GetProperty("limits");

        Assert.AreEqual(-50.0, limits.GetProperty("temperatureMin").GetDouble());
        Assert.AreEqual(150.0, limits.GetProperty("temperatureMax").GetDouble());
        Assert.AreEqual(300.0, limits.GetProperty("pressureMin").GetDouble());
        Assert.AreEqual(1100.0, limits.GetProperty("pressureMax").GetDouble());
        Assert.AreEqual(1, limits.GetProperty("rateMinSeconds").GetInt32());
        Assert.AreEqual(5, limits.GetProperty("rateMaxSeconds").GetInt32());
        CollectionAssert.AreEqual(
            new[] { 30, 60, 180 },
            limits.GetProperty("graphWindowMinutes").EnumerateArray().Select(w => w.GetInt32()).ToArray());
    }

    /// <summary>Valid thresholds are saved, returned and written to the settings file (FR-THR-01 to FR-THR-04).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Thresholds_AreSaved()
    {
        var body = new { temperature = new { low = 20, high = 30 }, pressure = new { low = 400, high = 900 } };

        var settings = await ReadJson(await Send(HttpMethod.Put, "/api/settings/thresholds", body), HttpStatusCode.OK);

        Assert.AreEqual(30.0, settings.GetProperty("temperature").GetProperty("high").GetDouble());
        var again = (await GetJson("/api/settings")).GetProperty("settings");
        Assert.AreEqual(400.0, again.GetProperty("pressure").GetProperty("low").GetDouble());
        StringAssert.Contains(await File.ReadAllTextAsync(_factory.SettingsPath), "\"high\": 30");
    }

    /// <summary>A low limit that is not below the high limit is refused with the plain message, and nothing is saved.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Thresholds_LowAboveHigh_AreRefused()
    {
        var body = new { temperature = new { low = 40, high = 20 }, pressure = new { low = 400, high = 900 } };

        var problem = await ReadJson(await Send(HttpMethod.Put, "/api/settings/thresholds", body), HttpStatusCode.BadRequest);

        AssertFriendlyProblem(problem, 400);
        Assert.AreEqual("The low temperature limit must be lower than the high temperature limit.", problem.GetProperty("errors")[0].GetString());
        var settings = (await GetJson("/api/settings")).GetProperty("settings");
        Assert.AreEqual(15.0, settings.GetProperty("temperature").GetProperty("low").GetDouble());
        Assert.IsFalse(File.Exists(_factory.SettingsPath));
    }

    /// <summary>Limits outside the sensor range, and missing fields, are refused.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="body">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("{\"temperature\":{\"low\":-100,\"high\":30},\"pressure\":{\"low\":400,\"high\":900}}")]
    [DataRow("{\"temperature\":{\"low\":20,\"high\":30},\"pressure\":{\"low\":100,\"high\":900}}")]
    [DataRow("{\"temperature\":{\"low\":20,\"high\":30}}")]
    [DataRow("{}")]
    public async Task Thresholds_InvalidBodies_AreRefused(string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/settings/thresholds") { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

        var problem = await ReadJson(await _client.SendAsync(request), HttpStatusCode.BadRequest);

        AssertFriendlyProblem(problem, 400);
    }

    /// <summary>The acquisition rate must be 1 to 5 seconds (FR-ACQ-03).</summary>
    /// <returns>Nothing.</returns>
    /// <param name="seconds">A test input; see the DataRow attributes.</param>
    /// <param name="expected">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(1, HttpStatusCode.OK)]
    [DataRow(5, HttpStatusCode.OK)]
    [DataRow(0, HttpStatusCode.BadRequest)]
    [DataRow(6, HttpStatusCode.BadRequest)]
    public async Task Rate_IsChecked(int seconds, HttpStatusCode expected)
    {
        var response = await Send(HttpMethod.Put, "/api/settings/rate", new { seconds });

        var body = await ReadJson(response, expected);
        if (expected == HttpStatusCode.BadRequest)
        {
            AssertFriendlyProblem(body, 400);
            StringAssert.Contains(body.GetProperty("detail").GetString()!, "between 1 and 5 seconds");
        }
        else
        {
            Assert.AreEqual(seconds, body.GetProperty("acquisitionRateSeconds").GetInt32());
        }
    }

    /// <summary>Each graph window must be 30 minutes, 1 hour or 3 hours (FR-GRF-05).</summary>
    /// <returns>Nothing.</returns>
    /// <param name="minutes">A test input; see the DataRow attributes.</param>
    /// <param name="expected">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(60, HttpStatusCode.OK)]
    [DataRow(30, HttpStatusCode.OK)]
    [DataRow(180, HttpStatusCode.OK)]
    [DataRow(120, HttpStatusCode.BadRequest)]
    [DataRow(90, HttpStatusCode.BadRequest)]
    [DataRow(360, HttpStatusCode.BadRequest)]
    public async Task GraphWindow_IsChecked(int minutes, HttpStatusCode expected)
    {
        var temperature = await Send(HttpMethod.Put, "/api/settings/display", new { temperatureWindowMinutes = minutes });
        await ReadJson(temperature, expected);

        var pressure = await Send(HttpMethod.Put, "/api/settings/display", new { pressureWindowMinutes = minutes });
        await ReadJson(pressure, expected);
    }

    /// <summary>Each graph keeps its own window; a graph that is left out is not changed (FR-GRF-05).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task GraphWindows_AreIndependent()
    {
        await ReadJson(await Send(HttpMethod.Put, "/api/settings/display", new { temperatureWindowMinutes = 30 }), HttpStatusCode.OK);
        var both = await ReadJson(await Send(HttpMethod.Put, "/api/settings/display", new { pressureWindowMinutes = 180 }), HttpStatusCode.OK);

        Assert.AreEqual(30, both.GetProperty("display").GetProperty("temperatureWindowMinutes").GetInt32());
        Assert.AreEqual(180, both.GetProperty("display").GetProperty("pressureWindowMinutes").GetInt32());
    }

    /// <summary>A request that names no graph is refused with a plain message.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task GraphWindow_WithNoGraph_IsRefused()
    {
        var response = await Send(HttpMethod.Put, "/api/settings/display", new { });

        await ReadJson(response, HttpStatusCode.BadRequest);
    }

    /// <summary>Reset restores the defaults (FR-CFG-03).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Reset_RestoresTheDefaults()
    {
        await Send(HttpMethod.Put, "/api/settings/rate", new { seconds = 4 });

        var settings = await ReadJson(await Send(HttpMethod.Post, "/api/settings/reset"), HttpStatusCode.OK);

        Assert.AreEqual(1, settings.GetProperty("acquisitionRateSeconds").GetInt32());
        Assert.AreEqual(1, (await GetJson("/api/settings")).GetProperty("settings").GetProperty("acquisitionRateSeconds").GetInt32());
    }

    /// <summary>In Runtime mode manual values are refused with a plain message (FR-MODE-03).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SimulationInput_InRuntimeMode_IsAConflict()
    {
        await ConnectAsync();

        var problem = await ReadJson(await Send(HttpMethod.Post, "/api/simulation/input", new { temperature = 25, pressure = 650 }), HttpStatusCode.Conflict);

        AssertFriendlyProblem(problem, 409);
        Assert.AreEqual("That is not possible in the current mode of the device.", problem.GetProperty("detail").GetString());
    }

    /// <summary>In Simulation mode manual values are accepted and shown live from the next reading on (FR-SIM-01).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SimulationInput_InSimulationMode_DrivesTheLiveReading()
    {
        await ConnectAsync();
        await Send(HttpMethod.Put, "/api/mode", new { mode = "Simulation" });

        var response = await Send(HttpMethod.Post, "/api/simulation/input", new { temperature = 31.5, pressure = 720.25 });
        await TakeReadingAsync();

        Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode);
        var latest = (await GetJson("/api/live/state")).GetProperty("latestSample");
        Assert.AreEqual(31.5, latest.GetProperty("temperature").GetDouble(), 1e-9);
        Assert.AreEqual(720.25, latest.GetProperty("pressure").GetDouble(), 1e-9);
        Assert.AreEqual("Simulation", latest.GetProperty("mode").GetString());
    }

    /// <summary>Values outside the sensor range are refused (FR-SIM-02).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SimulationInput_OutOfRange_IsRefused()
    {
        await ConnectAsync();
        await Send(HttpMethod.Put, "/api/mode", new { mode = "Simulation" });

        var problem = await ReadJson(await Send(HttpMethod.Post, "/api/simulation/input", new { temperature = 500, pressure = 650 }), HttpStatusCode.BadRequest);

        AssertFriendlyProblem(problem, 400);
        Assert.AreEqual("The temperature must be between -50 and 150 °C.", problem.GetProperty("errors")[0].GetString());
    }

    /// <summary>The live state is empty before a reading and shows the newest sample after one.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task LiveState_FollowsTheReadings()
    {
        var before = await GetJson("/api/live/state");
        Assert.AreEqual(JsonValueKind.Null, before.GetProperty("latestSample").ValueKind);
        Assert.IsTrue(before.GetProperty("databaseAvailable").GetBoolean());

        await ConnectAsync();
        await TakeReadingAsync();
        var after = await GetJson("/api/live/state");

        Assert.AreEqual("Connected", after.GetProperty("connection").GetProperty("state").GetString());
        var sample = after.GetProperty("latestSample");
        Assert.AreEqual("Runtime", sample.GetProperty("mode").GetString());
        Assert.IsTrue(sample.GetProperty("temperatureInRange").GetBoolean());
        Assert.AreEqual(0, after.GetProperty("activeAlarms").GetArrayLength());
    }

    /// <summary>
    /// A value above the user's limit raises an alarm that is listed as active, kept in the history,
    /// and acknowledged without losing the history (FR-ALM-01, FR-ALM-03, FR-ALM-04).
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Alarms_AreRaisedListedAndAcknowledged()
    {
        await ConnectAsync();
        await Send(HttpMethod.Put, "/api/mode", new { mode = "Simulation" });
        await Send(HttpMethod.Post, "/api/simulation/input", new { temperature = 55, pressure = 650 });
        await TakeReadingAsync();

        var active = await GetJson("/api/alarms/active");
        Assert.AreEqual(1, active.GetArrayLength());
        var alarm = active[0];
        Assert.AreEqual("Temperature", alarm.GetProperty("quantity").GetString());
        Assert.AreEqual("High", alarm.GetProperty("type").GetString());
        Assert.AreEqual(55.0, alarm.GetProperty("value").GetDouble());
        Assert.AreEqual(50.0, alarm.GetProperty("limit").GetDouble());
        var id = alarm.GetProperty("id").GetInt64();
        Assert.IsGreaterThan(0, id);

        var history = await GetJson("/api/alarms");
        Assert.AreEqual(1, history.GetArrayLength());

        var ack = await Send(HttpMethod.Post, $"/api/alarms/{id}/ack");
        Assert.AreEqual(HttpStatusCode.NoContent, ack.StatusCode);
        Assert.IsTrue((await GetJson("/api/alarms/active"))[0].GetProperty("acknowledged").GetBoolean());
        Assert.IsTrue((await GetJson("/api/alarms"))[0].GetProperty("acknowledged").GetBoolean());

        await Send(HttpMethod.Post, "/api/simulation/input", new { temperature = 30, pressure = 650 });
        await TakeReadingAsync();
        Assert.AreEqual(0, (await GetJson("/api/alarms/active")).GetArrayLength());
        var ended = (await GetJson("/api/alarms"))[0];
        Assert.AreNotEqual(JsonValueKind.Null, ended.GetProperty("endUtc").ValueKind);
        Assert.IsTrue(ended.GetProperty("acknowledged").GetBoolean(), "The history is kept after the alarm ends.");
    }

    /// <summary>Acknowledging an alarm that does not exist is a plain 404.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Acknowledge_UnknownAlarm_Is404()
    {
        var problem = await ReadJson(await Send(HttpMethod.Post, "/api/alarms/12345/ack"), HttpStatusCode.NotFound);

        AssertFriendlyProblem(problem, 404);
    }

    /// <summary>The alarm history needs a range that ends after it starts.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task AlarmHistory_WithABackwardsRange_IsRefused()
    {
        var problem = await ReadJson(
            await _client.GetAsync("/api/alarms?from=2026-12-02T10:00:00Z&to=2026-12-02T09:00:00Z"),
            HttpStatusCode.BadRequest);

        AssertFriendlyProblem(problem, 400);
    }

    /// <summary>The archive returns coloured points within the budget, for both threshold modes (FR-DAT-03, FR-DAT-04).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Archive_ReturnsColouredPoints()
    {
        await ConnectAsync();
        await Send(HttpMethod.Put, "/api/mode", new { mode = "Simulation" });
        foreach (var temperature in new[] { 25, 55, 25 })
        {
            await Send(HttpMethod.Post, "/api/simulation/input", new { temperature, pressure = 650 });
            await TakeReadingAsync();
        }

        var from = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddHours(-1).ToString("o"));
        var to = Uri.EscapeDataString(DateTimeOffset.UtcNow.ToString("o"));
        var stored = await GetJson($"/api/archive/samples?from={from}&to={to}&maxPoints=100&thresholds=stored");

        Assert.AreEqual(3, stored.GetProperty("sampleCount").GetInt32());
        Assert.AreEqual("Stored", stored.GetProperty("mode").GetString());
        var points = stored.GetProperty("points");
        CollectionAssert.AreEqual(new[] { true, false, true }, points.EnumerateArray().Select(p => p.GetProperty("temperatureInRange").GetBoolean()).ToArray());

        await Send(HttpMethod.Put, "/api/settings/thresholds", new { temperature = new { low = 15, high = 60 }, pressure = new { low = 300, high = 1100 } });
        var current = await GetJson($"/api/archive/samples?from={from}&to={to}&maxPoints=100&thresholds=current");

        Assert.IsTrue(current.GetProperty("points").EnumerateArray().All(p => p.GetProperty("temperatureInRange").GetBoolean()));
        Assert.AreEqual(60.0, current.GetProperty("points")[0].GetProperty("tempHigh").GetDouble());
    }

    /// <summary>A bad archive range, budget or mode is refused with plain words.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="url">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("/api/archive/samples?from=2026-12-02T10:00:00Z&to=2026-12-02T09:00:00Z")]
    [DataRow("/api/archive/samples?from=2026-12-02T09:00:00Z&to=2026-12-02T10:00:00Z&maxPoints=5")]
    [DataRow("/api/archive/samples?from=2026-12-02T09:00:00Z&to=2026-12-02T10:00:00Z&maxPoints=99999")]
    [DataRow("/api/archive/samples?from=2026-12-02T09:00:00Z&to=2026-12-02T10:00:00Z&thresholds=banana")]
    [DataRow("/api/archive/samples?from=2026-11-30T09:00:00Z&to=2026-12-02T10:00:00Z")]
    [DataRow("/api/archive/samples?from=2026-12-02T09:00:00Z&to=2099-01-01T00:00:00Z")]
    [DataRow("/api/archive/samples?from=yesterday&to=today")]
    [DataRow("/api/archive/samples")]
    public async Task Archive_BadQueries_AreRefused(string url)
    {
        var problem = await ReadJson(await _client.GetAsync(url), HttpStatusCode.BadRequest);

        AssertFriendlyProblem(problem, 400);
    }

    /// <summary>An unknown route is a plain 404, not an error page.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task UnknownRoute_Is404()
    {
        var response = await _client.GetAsync("/api/does-not-exist");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>The backend accepts only the host name localhost (NFR-SEC-01).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task OtherHostNames_AreRefused()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Host = "evil.example.com";

        var response = await _client.SendAsync(request);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>The server is configured to listen on localhost only (NFR-SEC-01).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void TheConfiguredAddress_IsLocalhost()
    {
        var configuration = _factory.Services.GetRequiredService<IConfiguration>();

        StringAssert.StartsWith(configuration["Kestrel:Endpoints:Http:Url"], "http://localhost:");
        Assert.AreEqual("localhost", configuration["AllowedHosts"]);
    }

    /// <summary>Only the Angular development origin gets CORS permission.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Cors_AllowsOnlyTheAngularOrigin()
    {
        var allowed = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        allowed.Headers.Add("Origin", "http://localhost:4200");
        var other = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        other.Headers.Add("Origin", "http://evil.example.com");

        var allowedResponse = await _client.SendAsync(allowed);
        var otherResponse = await _client.SendAsync(other);

        Assert.AreEqual("http://localhost:4200", allowedResponse.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.IsFalse(otherResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
