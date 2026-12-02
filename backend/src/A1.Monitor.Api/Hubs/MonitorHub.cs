using Microsoft.AspNetCore.SignalR;

namespace A1.Monitor.Api.Hubs;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The SignalR hub that pushes live events to the UI, at /hubs/monitor.
/// </summary>
/// <remarks>
/// Events (server to client): sample, alarm, connectionState, modeChanged,
/// configChanged and error. The hub has no methods for the client to call;
/// commands go through the REST API. The events are sent by SignalRLiveNotifier.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class MonitorHub : Hub
{
}
