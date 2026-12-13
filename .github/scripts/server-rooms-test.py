#!/usr/bin/env python3
"""Chat room management test for the TDV server binary.

Checks the server starts with the default permanent rooms saved in rooms.json (and no built-in "Admins" room),
that rooms can be added from the server window and by an admin in the game (with or without a password), that a
player can join a permanent room, and that removing a room (permanent or made by a player) sends the people in it
back to the lobby with a spoken reason. Then restarts the server to check the saved rooms came back.

Usage: server-rooms-test.py <path-to-TDVServer>
"""
import importlib.util
import json
import os
import queue
import struct
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))


def load(name, file):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, file))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


mp = load("mp", "server-multiplayer-test.py")
acc = load("acc", "server-accounts-test.py")
console = load("console", "server-console-test.py")
s = mp.dotnet_string

CMD_SERVER_MESSAGE = 8
CMD_CREATE_ROOM = 30
CMD_JOIN_ROOM = 31
CMD_LEAVE_ROOM = 32
CMD_VIEW_ROOMS = 33
ADMIN_LIST_ROOMS, ADMIN_ADD_ROOM, ADMIN_REMOVE_ROOM = 9, 10, 11


def saved_rooms(data_dir):
    return {r["Name"]: r.get("Password") for r in json.load(open(os.path.join(data_dir, "rooms.json")))}


def view_rooms(player):
    """The rooms the game's "Join chat room" menu shows: [(id, name, passworded)]."""
    player.drain()
    player.send(mp.command(CMD_VIEW_ROOMS))
    body = acc.response_body(player)
    count = struct.unpack("<h", body[:2])[0]
    pos, rooms = 2, []
    for _ in range(count):
        rid, pos = mp.read_dotnet_string(body, pos)
        name, pos = mp.read_dotnet_string(body, pos)
        rooms.append((rid, name, body[pos] == 1))
        pos += 1
    return rooms


def join_room(player, rid, password=None):
    player.drain()
    player.send(mp.command(CMD_JOIN_ROOM, s(rid) + (s(password) if password is not None else b"")))
    return acc.response_body(player)[0] == 1


def wait_for_command(player, cmd, text=None, timeout=10):
    """Waits for a frame [1, cmd, ...] (holding text, if given) and returns it."""
    deadline = time.time() + timeout
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 2 and f[0] == 1 and f[1] == cmd and (text is None or text.encode() in f):
            return f
    raise AssertionError("%s never got command %d%s" % (player.name, cmd, "" if text is None else " with " + repr(text)))


def room_id(rooms, name):
    ids = [r[0] for r in rooms if r[1] == name]
    assert len(ids) == 1, "expected one room called %s in %s" % (name, rooms)
    return ids[0]


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-rooms-")
    server = console.Server(binary, port, data_dir)
    try:
        print("A new server starts with the default rooms, saved, and no built-in Admins room")
        assert saved_rooms(data_dir) == {"Foo Bar": None, "For Your Kids": None}, saved_rooms(data_dir)
        listed = server.type("rooms", "Use removeroom")
        assert "Admins" not in listed, listed

        alice = mp.Player(port, "Alice", "alicepw")
        bob = mp.Player(port, "Bob", "bobpw1")
        carol = mp.Player(port, "Carol", "carolpw")
        server.type("makeadmin Alice", "Alice is now an admin")

        print("Adding rooms from the server window and the game")
        server.type("addroom Pilots Lounge password secret", "The room Pilots Lounge is added with a password")
        server.type("addroom pilots lounge", "There is already a permanent room called Pilots Lounge")
        ok, message, _ = acc.admin(alice, ADMIN_ADD_ROOM, s("Hangar") + s(""))
        assert ok and "Hangar is added" in message, message
        ok, message, _ = acc.admin(bob, ADMIN_ADD_ROOM, s("Sneaky") + s(""))
        assert not ok and "Only admins" in message, message
        assert saved_rooms(data_dir) == {"Foo Bar": None, "For Your Kids": None, "Pilots Lounge": "secret", "Hangar": None}, saved_rooms(data_dir)

        print("Bob joins the password-protected room; Carol makes her own room")
        rooms = view_rooms(bob)
        lounge = room_id(rooms, "Pilots Lounge")
        assert [r for r in rooms if r[0] == lounge][0][2], "Pilots Lounge should be password protected"
        assert not join_room(bob, lounge, "wrong"), "a wrong room password was accepted"
        assert join_room(bob, lounge, "secret"), "Bob couldn't join Pilots Lounge"
        carol.send(mp.command(CMD_CREATE_ROOM, bytes([0]) + s("Carols Place")))
        time.sleep(0.5)

        ok, _, listed = acc.admin(alice, ADMIN_LIST_ROOMS)
        names = [d for _, d in listed]
        assert ok and len(listed) == 5, listed
        assert any(d.startswith("Pilots Lounge, permanent, password protected, 1 person") for d in names), names
        assert any(d.startswith("Carols Place, made by a player, 1 person") for d in names), names

        print("Removing a room sends the people in it back to the lobby")
        bob.drain()
        ok, message, _ = acc.admin(alice, ADMIN_REMOVE_ROOM, s(lounge))
        assert ok and "back in the lobby" in message, message
        wait_for_command(bob, CMD_SERVER_MESSAGE, "closed by Alice")
        wait_for_command(bob, CMD_LEAVE_ROOM)
        ok, message, _ = acc.admin(alice, ADMIN_REMOVE_ROOM, s(lounge))
        assert not ok and "already gone" in message, message
        assert "Pilots Lounge" not in saved_rooms(data_dir)

        carol.drain()
        server.type("removeroom carols place", "The room Carols Place is removed, and the person in it is back in the lobby")
        wait_for_command(carol, CMD_SERVER_MESSAGE, "closed by the server console")
        wait_for_command(carol, CMD_LEAVE_ROOM)
        server.type("removeroom nowhere", "No room matches nowhere")
        assert "Carols Place" not in [r[1] for r in view_rooms(bob)]

        print("Chat still works for Bob in the lobby after his room was removed")
        bob.drain()
        bob.send(mp.command(acc.CMD_CHAT, b"\x00" + s("hello lobby")))
        wait_for_command(carol, acc.CMD_CHAT, "hello lobby")

        for p in (alice, bob, carol):
            p.sock.close()
        server.exit()

        print("The saved rooms come back after a restart")
        server = console.Server(binary, port, data_dir)
        listed = server.type("rooms", "Use removeroom")
        for name in ("Foo Bar", "For Your Kids", "Hangar"):
            assert name + ", permanent" in listed, (name, listed)
        assert "Pilots Lounge" not in listed and "Carols Place" not in listed, listed
        server.type("removeroom 1", "The room Foo Bar is removed.")
        assert "Foo Bar" not in saved_rooms(data_dir)
        server.exit()
        print("Chat room management test passed.")
    except Exception:
        if server.proc.poll() is None:
            server.proc.kill()
        time.sleep(0.2)
        print(server.text())
        raise


if __name__ == "__main__":
    main()
