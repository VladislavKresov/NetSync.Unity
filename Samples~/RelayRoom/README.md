# Relay Room sample

Player-hosted rooms through a relay, with a private invite and UDP hole punching.

## Setup

1. Create an empty scene and add an empty GameObject with **RelayRoomSample**.
2. Build and run two instances on one machine. In the first press **Host a room** (it also runs the relay), then **Copy private invite**.
3. Paste the invite into the second instance and press **Join by invite**.

The invite contains a room code and a separate random secret. Share it privately with the players. Anyone with the invite can join. The relay receives the room code. The host and clients use the secret for the pre-shared key exchange and enable payload encryption on every channel.

For a remote relay, run `NetRelayServer` on a machine with a public address, enter that address on both sides and turn off **Run the relay in this instance**. The stream slot always goes through the relay. UDP goes direct when the NATs allow it and falls back to the relay otherwise.
