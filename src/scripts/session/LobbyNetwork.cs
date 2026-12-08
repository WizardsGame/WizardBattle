using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Godot;

namespace WizardBattle.Session;

public partial class LobbyNetwork : Node
{
    public const int DefaultPort = 7000;
    private const int TransportPeerLimit = 4095;
    private ENetMultiplayerPeer _server;

    public Error StartHosting()
    {
        if (_server != null) return Error.Ok;

        var server = new ENetMultiplayerPeer();
        // Лимит допущенных игроков задаётся отдельно и может меняться в открытом лобби.
        var error = server.CreateServer(DefaultPort, TransportPeerLimit);
        if (error != Error.Ok)
        {
            server.Dispose();
            return error;
        }

        _server = server;
        Multiplayer.MultiplayerPeer = server;
        return Error.Ok;
    }

    public void StopHosting()
    {
        if (_server == null) return;

        var server = _server;
        _server = null;
        if (Multiplayer.MultiplayerPeer == server)
            Multiplayer.MultiplayerPeer = null;
        server.Close();
        server.Dispose();
    }

    public static string[] GetLocalEndpoints()
    {
        var addresses = IP.GetLocalAddresses()
            .Where(address => IPAddress.TryParse(address, out var ip) &&
                ip.AddressFamily == AddressFamily.InterNetwork &&
                !IPAddress.IsLoopback(ip) && !ip.Equals(IPAddress.Any))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(address => address, StringComparer.Ordinal)
            .ToArray();

        if (addresses.Length == 0) addresses = new[] { "127.0.0.1" };
        return addresses.Select(address => $"{address}:{DefaultPort}").ToArray();
    }
}
