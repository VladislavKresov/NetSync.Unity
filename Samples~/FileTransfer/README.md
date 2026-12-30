# File Transfer sample

Streams a test file on a `ReliableOrdered` + `Low` channel while a real-time channel keeps running.

## Setup

1. Create an empty scene and add an empty GameObject with **FileTransferSample**.
2. Build and run two instances: **Receive files** in one, **Send files** in the other (LAN discovery connects them).
3. Press **Send a 32 MiB test file** and watch the round trip of the real-time channel while it runs.

The sender reports when it has queued the data. Check the receiver for the saved path. Each connection accepts one transfer at a time with a known length up to 32 MiB. The receiver chooses a fresh local name in the cache's `Received` folder, writes a `.part` file and renames it to `.bin` on completion.
