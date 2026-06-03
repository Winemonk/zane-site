using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Zane.Api.Hubs;

[Authorize(Roles = "Reader,Admin")]
public sealed class NotificationHub : Hub
{
}
