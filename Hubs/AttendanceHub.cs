using Microsoft.AspNetCore.SignalR;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;

namespace VivuqeQRSystem.Hubs
{
    [Authorize]
    public class AttendanceHub : Hub
    {
        public async Task JoinEventGroup(string eventId)
        {
            if (!string.IsNullOrEmpty(eventId))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, eventId);
            }
        }

    }
}
