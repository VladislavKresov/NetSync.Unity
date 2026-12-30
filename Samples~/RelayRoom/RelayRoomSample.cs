using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using NetSync;
using NetSync.Relay;
using NetSync.Unity;
using UnityEngine;

namespace NetSync.Unity.Samples {
    /// <summary>
    /// The host shares a private invite with the players. Only the room code goes to the relay.
    /// Chat and state use encrypted channels even when UDP takes the direct, hole-punched path.
    /// The host can run the demo relay locally or use NetRelayServer on a public server.
    /// Setup: empty scene, one GameObject with this component.
    /// </summary>
    [RequireComponent(typeof(NetSyncManager))]
    public class RelayRoomSample : MonoBehaviour {
        private const byte ChatChannel = 0;
        private const byte StateChannel = 1;
        private const int SecretLength = 32;

        private NetSyncManager _net;
        private NetRelayServer _localRelay;
        private readonly List<string> _lines = new List<string>();
        private string _relayAddress = "127.0.0.1";
        private string _relayPort = "7000";
        private bool _runRelayHere = true;
        private string _invite = "";
        private string _joinError = "";
        private string _input = "";
        private bool _started;

        private void Awake() {
            _net = GetComponent<NetSyncManager>();
            _net.startAutomatically = false;
            _net.lanDiscovery = false;
            _net.useRelay = true;
            _net.port = 0; // the host's own port doesn't matter: players come through the relay
            _net.keyExchange = KeyExchangeMode.PresharedKey;
            _net.channels.ForEach(channel => channel.encryption = true);

            _net.Connected += () => _lines.Add($"<in the room, {_net.Client.CipherSuite}>");
            _net.Disconnected += reason => _lines.Add($"<left the room: {reason}>");
            _net.ConnectFailed += error => {
                if (_net.role == NetSyncManager.NetRole.Client) {
                    _started = false;
                    _joinError = $"Could not join: {error.Message}";
                }
                else {
                    _lines.Add($"<local client failed: {error.Message}>");
                }
            };
            _net.DataReceived += (channel, data) => {
                if (channel == ChatChannel) {
                    _lines.Add(Encoding.UTF8.GetString(data));
                }
            };
            _net.ServerDataReceived += (connection, channel, data) => {
                if (channel == ChatChannel) {
                    _net.Broadcast(ChatChannel, data);
                }
            };
        }

        private bool ConfigureRelay() {
            if (string.IsNullOrWhiteSpace(_relayAddress) || !ushort.TryParse(_relayPort, out ushort port) || port == 0) {
                _joinError = "Enter a relay address and a port from 1 to 65535.";
                return false;
            }
            _net.relayAddress = _relayAddress.Trim();
            _net.relayPort = port;
            return true;
        }

        private async Task HostAsync() {
            if (!ConfigureRelay()) {
                return;
            }
            _started = true;
            try {
                if (_runRelayHere) {
                    _localRelay = new NetRelayServer(UnityNetLogger.Instance);
                    await _localRelay.StartAsync(_net.relayPort);
                }
                _net.roomCode = RelayRoom.NewRoomCode();
                _net.presharedKeyPassphrase = RelayRoom.NewRoomCode(SecretLength);
                _net.role = NetSyncManager.NetRole.Host;
                await _net.StartHostAsync();
                if (_net.IsServer) {
                    return;
                }
                _joinError = "Could not open the room. Check the relay address and console.";
            }
            catch (System.Exception ex) {
                _joinError = $"Could not start the relay: {ex.Message}";
            }
            _localRelay?.Dispose();
            _localRelay = null;
            _started = false;
        }

        private void Join() {
            string invite = _invite.Trim();
            int separator = invite.IndexOf(':');
            if (separator != 6 || invite.Length - separator - 1 != SecretLength) {
                _joinError = "Paste the complete invite from the host.";
                return;
            }
            if (!ConfigureRelay()) {
                return;
            }
            _net.roomCode = invite.Substring(0, separator);
            _net.presharedKeyPassphrase = invite.Substring(separator + 1);
            _net.role = NetSyncManager.NetRole.Client;
            _started = true;
            _ = _net.StartClientAsync();
        }

        private void OnGUI() {
            GUILayout.BeginArea(new Rect(10, 10, 420, 340), GUI.skin.box);
            if (!_started) {
                GUILayout.Label("Relay address and port");
                GUILayout.BeginHorizontal();
                _relayAddress = GUILayout.TextField(_relayAddress);
                _relayPort = GUILayout.TextField(_relayPort, GUILayout.Width(70));
                GUILayout.EndHorizontal();
                _runRelayHere = GUILayout.Toggle(_runRelayHere, "Run the relay in this instance (for testing)");
                if (GUILayout.Button("Host a room")) {
                    _ = HostAsync();
                }
                GUILayout.Space(10);
                GUILayout.Label("Private invite from the host");
                _invite = GUILayout.PasswordField(_invite, '*');
                if (GUILayout.Button("Join by invite")) {
                    Join();
                }
                GUILayout.Label(_joinError);
                GUILayout.EndArea();
                return;
            }

            if (_net.RoomCode != null) {
                GUILayout.Label($"Room code: {_net.RoomCode}");
                if (_net.IsServer && GUILayout.Button("Copy private invite")) {
                    GUIUtility.systemCopyBuffer = $"{_net.RoomCode}:{_net.presharedKeyPassphrase}";
                }
            }
            if (_localRelay != null) {
                GUILayout.Label($"Relayed: {_localRelay.RelayedTcpBytes} B TCP, {_localRelay.RelayedUdpBytes} B UDP");
            }
            foreach (var line in _lines) {
                GUILayout.Label(line);
            }
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            _input = GUILayout.TextField(_input, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("Send", GUILayout.Width(60)) && _input.Length > 0 && _net.IsClient) {
                _net.Send(ChatChannel, Encoding.UTF8.GetBytes(_input));
                _input = "";
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void Update() {
            if (_net.IsClient && Time.frameCount % 10 == 0) {
                _net.Send(StateChannel, new byte[32]); // UDP traffic: watch it leave the relay once the punch succeeds
            }
        }

        private void OnDestroy() => _localRelay?.Dispose();
    }
}
