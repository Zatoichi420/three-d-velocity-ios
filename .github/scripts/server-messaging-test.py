#!/usr/bin/env python3
"""Private messaging test for the TDV server binary.

Puts one player in the hangar, one in the free-for-all and one in a chat room, then checks that:

  * the login says the server has the messaging update (LoginMessages.messaging),
  * the player list (cmd_listPlayers) has everyone on the server and says where they are,
  * private messages (cmd_privateMessage) reach players in a game and in a chat room, by tag or by call sign,
  * the old way (cmd_chat marked private, from games before this update) reaches anyone too,
  * the sender is told when the other player has left, or when they message themselves,
  * cmd_whois from inside a game lists everyone on the server, not just that game.

Usage: server-messaging-test.py <path-to-TDVServer>
"""
import importlib.util
import os
import queue
import socket
import struct
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("mp", os.path.join(HERE, "server-multiplayer-test.py"))
mp = importlib.util.module_from_spec(spec)
spec.loader.exec_module(mp)
spec = importlib.util.spec_from_file_location("accounts", os.path.join(HERE, "server-accounts-test.py"))
accounts = importlib.util.module_from_spec(spec)
spec.loader.exec_module(accounts)

CMD_CHAT = 7
CMD_JOIN_FFA = 9
CMD_WHOIS = 15
CMD_CREATE_CHAT_ROOM = 30
CMD_LIST_PLAYERS = 47
CMD_PRIVATE_MESSAGE = 48

MESSAGING = 32768
TYPE_CRITICAL, TYPE_PRIVATE = 3, 4

s = mp.dotnet_string


def wait_for_chat(player, wanted_type, contains, timeout=10):
    """Waits for a cmd_chat frame of the given type whose text contains the given words. Returns the text."""
    deadline = time.time() + timeout
    seen = []
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 3 and f[0] == 1 and f[1] == CMD_CHAT:
            text, _ = mp.read_dotnet_string(f, 3)
            seen.append((f[2], text))
            if f[2] == wanted_type and contains in text:
                return text
    raise AssertionError("%s never got a type %d chat message with %r; got %r" % (player.name, wanted_type, contains, seen))


def no_chat(player, contains, seconds=1.5):
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 3 and f[0] == 1 and f[1] == CMD_CHAT:
            text, _ = mp.read_dotnet_string(f, 3)
            assert contains not in text, "%s should not have got %r" % (player.name, text)


def player_list(player):
    player.drain()
    player.send(mp.command(CMD_LIST_PLAYERS))
    body = accounts.response_body(player)
    count = struct.unpack("<h", body[:2])[0]
    pos = 2
    result = {}
    for _ in range(count):
        tag, pos = mp.read_dotnet_string(body, pos)
        name, pos = mp.read_dotnet_string(body, pos)
        admin = body[pos] == 1
        pos += 1
        where, pos = mp.read_dotnet_string(body, pos)
        result[name] = (tag, admin, where)
    print("  %s sees %s" % (player.name, result))
    return result


def whois(player):
    player.drain()
    player.send(mp.command(CMD_WHOIS))
    body = accounts.response_body(player)
    count = struct.unpack("<h", body[:2])[0]
    pos = 2
    names = []
    for _ in range(count):
        _, pos = mp.read_dotnet_string(body, pos)
        name, pos = mp.read_dotnet_string(body, pos)
        names.append(name)
    print("  %s's who-is: %s" % (player.name, names))
    return names


def private(player, tag, name, text):
    player.send(mp.command(CMD_PRIVATE_MESSAGE, s(tag) + s(name) + s(text)))


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-messaging-")
    proc, output = accounts.start_server(binary, port, data_dir)
    try:
        alice = mp.Player(port, "Alice")
        bob = mp.Player(port, "Bob")
        carol = mp.Player(port, "Carol")
        assert alice.flags & MESSAGING, "the login should say the server has the messaging update (flags=%d)" % alice.flags

        print("Bob joins the free-for-all, Carol makes a chat room, Alice stays in the hangar")
        bob.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0)))
        carol.send(mp.command(CMD_CREATE_CHAT_ROOM, bytes([0]) + s("Hangout")))
        time.sleep(1.5)

        players = player_list(alice)
        assert set(players) == {"Alice", "Bob", "Carol"}, players
        assert players["Alice"][2] == "in the hangar", players["Alice"]
        assert players["Bob"][2].startswith("in "), players["Bob"]
        assert players["Bob"][2] != "in the hangar", players["Bob"]
        assert players["Carol"][2] == "in the chat room Hangout", players["Carol"]
        assert players["Bob"][0] == bob.tag

        print("Bob asks from inside the game: the list has everyone on the server")
        assert set(player_list(bob)) == {"Alice", "Bob", "Carol"}
        names = whois(bob)
        assert sorted(names) == ["Alice", "Bob", "Carol"], names

        print("Alice (hangar) messages Bob (in a game) by tag")
        bob.drain()
        private(alice, bob.tag, "Bob", "hi bob")
        wait_for_chat(bob, TYPE_PRIVATE, "Alice (private): hi bob")

        print("Bob (in a game) messages Carol (in a chat room) by call sign only")
        carol.drain()
        private(bob, "", "carol", "hi carol")
        wait_for_chat(carol, TYPE_PRIVATE, "Bob (private): hi carol")

        print("Carol uses the old way (cmd_chat marked private) to reach Bob in the game")
        bob.drain()
        carol.send(mp.command(CMD_CHAT, bytes([1]) + s(bob.tag) + s("old style")))
        wait_for_chat(bob, TYPE_PRIVATE, "Carol (private): old style")
        no_chat(alice, "old style")

        print("Alice messages herself, then someone who isn't there")
        alice.drain()
        private(alice, alice.tag, "Alice", "me")
        wait_for_chat(alice, TYPE_CRITICAL, "yourself")
        private(alice, "no-such-tag", "Zed", "anyone?")
        wait_for_chat(alice, TYPE_CRITICAL, "Zed isn't on the server any more")

        print("Carol leaves; Alice's message to her is answered with a note")
        carol_tag = carol.tag
        alice.drain()
        carol.sock.shutdown(socket.SHUT_RDWR)
        carol.sock.close()
        wait_for_chat(alice, 2, "Carol has left the server", timeout=20)
        private(alice, carol_tag, "Carol", "still there?")
        wait_for_chat(alice, TYPE_CRITICAL, "Carol isn't on the server any more")
        print("PASS")
    finally:
        accounts.stop(proc, output)


if __name__ == "__main__":
    main()
