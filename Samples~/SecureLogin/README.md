# Secure Login sample

A key exchange with a pinned server identity, an encrypted login and server-side approval.

## Setup

1. Create an empty scene and add an empty GameObject with **SecureLoginSample**.
2. Build and run two instances on one machine: **Start server** in one, **Log in** in the other (`alice` / `secret`).
3. Try a wrong password: the refusal and the server's reason reach the client through `ConnectFailed`.

The two instances must share a trusted local cache directory. At startup the demo server writes its public key to `netsync-server.pub` there. The client requires a readable key of the expected size before attempting login. The handshake checks that the server owns that key before sending credentials. If the file is missing or damaged, restart the demo server.

In a real game, distribute the trusted public key with the client (`trustedServerKeys`, base64) and load `ServerIdentity` from the server's secret store. Use the sample accounts only for local testing.
