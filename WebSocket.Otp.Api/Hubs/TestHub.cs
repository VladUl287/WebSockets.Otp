using Microsoft.AspNetCore.SignalR;

namespace WebSockets.Otp.Api.Hubs;

public class ChatHub : Hub
{
    public async Task<object> SendMessage(string user, string message)
    {
        return null;

        await Clients.All.SendAsync("ReceiveMessage", user, message);
    }

    public override Task OnConnectedAsync()
    {
        return base.OnConnectedAsync();
    }
}
