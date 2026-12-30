using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using NetSync;
using NetSync.Peers;
using NetSync.Streams;
using NetSync.Unity;
using UnityEngine;

namespace NetSync.Unity.Samples {
    /// <summary>
    /// The client streams a test file over a low-priority reliable channel while the
    /// position channel keeps measuring its round trip.
    /// Setup: empty scene, one GameObject with this component.
    /// </summary>
    [RequireComponent(typeof(NetSyncManager))]
    public class FileTransferSample : MonoBehaviour {
        private const byte PingChannel = 1;
        private const byte FileChannel = 3;
        private const int TestFileBytes = 32 * 1024 * 1024;

        private NetSyncManager _net;
        private readonly HashSet<NetStreamReceiver> _receivers = new HashSet<NetStreamReceiver>();
        private string _folder;
        private string _status = "";
        private NetStreamInfo _receiving;
        private bool _sending;
        private float _pingMs = -1;
        private float _nextPing;

        private void Awake() {
            _net = GetComponent<NetSyncManager>();
            _net.startAutomatically = false;
            _net.channels.Add(new NetSyncManager.ChannelDefinition {
                id = FileChannel,
                transport = TransportType.Udp,
                reliability = ReliabilityMode.ReliableOrdered,
                priority = ChannelPriority.Low
            });
            _folder = Path.Combine(Application.temporaryCachePath, "Received");

            _net.ConnectionOpened += connection => connection.Tag = CreateReceiver();
            _net.ConnectionClosed += (connection, reason) => {
                if (connection.Tag is NetStreamReceiver receiver && _receivers.Remove(receiver)) {
                    receiver.Dispose();
                }
            };
            _net.ServerMessageReceived += (connection, channel, data) => {
                if (channel == FileChannel) {
                    ((NetStreamReceiver)connection.Tag).HandleMessage(data); // written straight from the network buffer
                }
                else if (channel == PingChannel) {
                    _net.Send(connection, PingChannel, data); // echo
                }
            };
            _net.MessageReceived += (channel, data) => {
                if (channel == PingChannel && data.Length == sizeof(float)) {
                    _pingMs = (Time.realtimeSinceStartup - BitConverter.ToSingle(data.Span)) * 1000f;
                }
            };
        }

        private NetStreamReceiver CreateReceiver() {
            // Only one temporary file per connection. Never use a sender's name as a path.
            string partial = null;
            var receiver = new NetStreamReceiver(info => {
                if (info.Length < 0 || info.Length > TestFileBytes) {
                    throw new IOException("This demo accepts files up to 32 MiB with a known length.");
                }
                Directory.CreateDirectory(_folder);
                string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".part");
                var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                partial = path;
                return file;
            }) { MaxActiveStreams = 1 };
            receiver.StreamStarted += info => _receiving = info;
            receiver.StreamCompleted += info => {
                if (_receiving == info) _receiving = null;
                string destination = Path.ChangeExtension(partial, ".bin");
                try {
                    File.Move(partial, destination);
                    _status = $"Saved {destination}";
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
                    _status = $"Could not save the file: {ex.Message}";
                    DeletePartial(partial);
                }
                partial = null;
            };
            receiver.StreamFailed += (info, reason) => {
                if (_receiving == info) _receiving = null;
                _status = $"Transfer failed: {reason}";
                if (partial != null) {
                    DeletePartial(partial);
                    partial = null;
                }
            };
            _receivers.Add(receiver);
            return receiver;
        }

        private static void DeletePartial(string path) {
            try {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
                Debug.LogWarning($"Could not remove the partial transfer: {ex.Message}");
            }
        }

        private void OnDestroy() {
            foreach (var receiver in _receivers) {
                receiver.Dispose();
            }
            _receivers.Clear();
        }

        private async Task SendTestFileAsync() {
            _sending = true;
            var client = _net.Client;
            string path = Path.Combine(Application.temporaryCachePath, Path.GetRandomFileName());
            try {
                _status = "Preparing the file…";
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                                                4096, FileOptions.DeleteOnClose);
                await Task.Run(() => {
                    var bytes = new byte[64 * 1024];
                    var random = new System.Random();
                    for (int written = 0; written < TestFileBytes; written += bytes.Length) {
                        random.NextBytes(bytes);
                        file.Write(bytes, 0, bytes.Length);
                    }
                });
                if (_net == null || _net.Client != client || !client.IsConnected) {
                    _status = "Transfer cancelled after disconnect.";
                    return;
                }
                file.Position = 0;
                _status = "Sending…";
                float started = Time.realtimeSinceStartup;
                await client.SendStreamAsync(FileChannel, file, "netsync-test.bin");
                _status = $"Queued {TestFileBytes / 1048576} MiB in {Time.realtimeSinceStartup - started:F1} s";
            }
            catch (Exception ex) {
                _status = $"Failed: {ex.Message}";
            }
            finally {
                _sending = false;
            }
        }

        private void Update() {
            if (_net.IsClient && Time.realtimeSinceStartup >= _nextPing) {
                _nextPing = Time.realtimeSinceStartup + 0.05f;
                _net.Send(PingChannel, BitConverter.GetBytes(Time.realtimeSinceStartup));
            }
        }

        private void OnGUI() {
            GUILayout.BeginArea(new Rect(10, 10, 460, 220), GUI.skin.box);
            if (!_net.IsServer && !_net.IsClient) {
                if (GUILayout.Button("Receive files (server)")) {
                    Begin(NetSyncManager.NetRole.Server);
                }
                if (GUILayout.Button("Send files (client, LAN)")) {
                    Begin(NetSyncManager.NetRole.Client);
                }
            }
            if (_net.IsClient) {
                GUILayout.Label($"Round trip on the real-time channel: {_pingMs:F1} ms");
                GUI.enabled = !_sending;
                if (GUILayout.Button($"Send a {TestFileBytes / 1048576} MiB test file")) {
                    _ = SendTestFileAsync();
                }
                GUI.enabled = true;
            }
            var receiving = _receiving;
            if (receiving != null) {
                GUILayout.Label($"Receiving {receiving.BytesReceived / 1048576f:F1} of {receiving.Length / 1048576f:F1} MiB");
            }
            GUILayout.Label(_status);
            GUILayout.EndArea();
        }

        private void Begin(NetSyncManager.NetRole role) {
            _net.role = role;
            _net.StartNetwork();
            _status = role == NetSyncManager.NetRole.Server ? "Waiting for a client" : "Searching for a server…";
        }
    }
}
