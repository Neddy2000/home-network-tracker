using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;

namespace HomeNetworkTracker.Processor.Hubs
{
    public class AlertHub : Hub
    {
        // Clients connect to this hub to receive real-time dashboard events.
        public async Task JoinDashboard()
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "DashboardGroup");
        }

        public async Task LeaveDashboard()
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, "DashboardGroup");
        }
    }
}
