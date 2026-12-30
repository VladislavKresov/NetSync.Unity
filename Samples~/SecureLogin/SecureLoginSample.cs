using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using NetSync;
using NetSync.Peers;
using NetSync.Unity;
using UnityEngine;

namespace NetSync.Unity.Samples {
    /// <summary>
    /// A local login demo. The client pins the server's public key from a shared local file.
    /// The password travels encrypted as connect data and the server decides who joins.
    /// Setup: empty scene, one GameObject with this component.
    /// </summary>
    [RequireComponent(typeof(NetSyncManager))]
    public class SecureLoginSample : MonoBehaviour {
        private static readonly Dictionary<string, string> Accounts = new Dictionary<string, string> {
            ["alice"] = "secret",
            ["bob"] = "hunter2"
        };

        private NetSyncManager _net;
        private NetIdentity _identity;
        private string _user = "alice";
        private string _password = "secret";
        private string _address = "127.0.0.1";
        private string _status = "";

        private string PublicKeyFile => Path.Combine(Application.temporaryCachePath, "netsync-server.pub");

        private void Awake() {
            _net = GetComponent<NetSyncManager>();
            _net.startAutomatically = false;
            _net.lanDiscovery = false;
            _net.autoReconnect = false;
            _net.channels.ForEach(channel => channel.encryption = channel.transport == TransportType.Tcp);

            _net.keyExchange = KeyExchangeMode.Ecdh;

            _net.ServerStarted += PublishServerKey;
            _net.ConnectionApprover = Approve;
            _net.ConnectionOpened += connection => _net.Send(connection, 0, Encoding.UTF8.GetBytes($"Welcome, {connection.Tag}!"));
            _net.DataReceived += (channel, data) => _status = $"Server says: {Encoding.UTF8.GetString(data)}\nProtection: {_net.Client.CipherSuite}";
            _net.ConnectFailed += error => _status = error is ConnectionRejectedException rejected
                ? $"Refused ({rejected.Rejection}): {rejected.Reason}"
                : $"Failed: {error.Message}";
        }

        // Runs on the server, after the handshake: the connect data has already been decrypted.
        private ValueTask<ConnectionDecision> Approve(ConnectionRequest request) {
            var parts = Encoding.UTF8.GetString(request.ConnectData.Span).Split(new[] { ':' }, 2);
            if (parts.Length != 2 || !Accounts.TryGetValue(parts[0], out var password) || !SameText(password, parts[1])) {
                return ConnectionDecision.Reject("invalid user or password");
            }
            request.Connection.Tag = parts[0];
            return ConnectionDecision.Accept();
        }

        // Comparison time doesn't depend on where the strings differ.
        private static bool SameText(string a, string b) {
            byte[] first = Encoding.UTF8.GetBytes(a), second = Encoding.UTF8.GetBytes(b);
            int difference = first.Length ^ second.Length;
            for (int i = 0; i < Math.Min(first.Length, second.Length); i++) {
                difference |= first[i] ^ second[i];
            }
            return difference == 0;
        }

        private async Task StartServerAsync() {
            // A real server loads this from a secret store; it must never ship in the client or the scene.
            _identity?.Dispose();
            _identity = NetIdentity.Generate();
            _net.ServerIdentity = _identity;
            _net.role = NetSyncManager.NetRole.Server;
            _status = "Starting server…";
            await _net.StartServerAsync();
            if (!_net.IsServer && _identity != null) {
                _status = "Could not start the server. Check the port and console.";
            }
        }

        private void PublishServerKey() {
            // A failed bind must leave the running instance's pinned key intact.
            try {
                File.WriteAllBytes(PublicKeyFile, _identity.PublicKey);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException) {
                _net.StopNetwork();
                _identity.Dispose();
                _identity = null;
                _net.ServerIdentity = null;
                _status = $"Could not save the demo server key: {ex.Message}";
                return;
            }
            _status = $"Server identity {_identity.Fingerprint}";
        }

        private void Login() {
            byte[] publicKey;
            try {
                publicKey = File.ReadAllBytes(PublicKeyFile);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException) {
                _status = $"Cannot read the server key. Start the local demo server first. {ex.Message}";
                return;
            }
            if (publicKey.Length != NetIdentity.PublicKeySize) {
                _status = "Invalid server key. Restart the local demo server.";
                return;
            }
            _net.trustedServerKeys.Clear();
            _net.trustedServerKeys.Add(Convert.ToBase64String(publicKey));
            _status = "Logging in…";
            _net.ConnectData = Encoding.UTF8.GetBytes($"{_user}:{_password}");
            _net.role = NetSyncManager.NetRole.Client;
            _net.address = _address;
            _ = _net.StartClientAsync();
        }

        private void OnGUI() {
            GUILayout.BeginArea(new Rect(10, 10, 420, 280), GUI.skin.box);
            GUILayout.Label("Key exchange + pinned server identity");
            if (_net.Server == null && !_net.IsClient) {
                if (GUILayout.Button("Start server")) {
                    _ = StartServerAsync();
                }
                GUILayout.Space(10);
                _address = GUILayout.TextField(_address);
                _user = GUILayout.TextField(_user);
                _password = GUILayout.PasswordField(_password, '*');
                if (GUILayout.Button("Log in")) {
                    Login();
                }
            }
            else if (_net.IsClient && GUILayout.Button("Log out")) {
                _net.StopNetwork();
                _status = "";
            }
            GUILayout.Space(10);
            GUILayout.Label(_status);
            GUILayout.EndArea();
        }

        private void OnDestroy() => _identity?.Dispose();
    }
}
