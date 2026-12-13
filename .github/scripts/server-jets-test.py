#!/usr/bin/env python3
"""Jet types test for the TDV server binary.

Games that know jet types send cmd_jetType (49) with the jet they'll fly. When players meet in a game, the server
tells each game that knows jet types which jet the others fly; games that never sent cmd_jetType (older games)
get nothing new. Unknown jet ids count as the original jet. The anti-cheat allows each jet's own missile load.

Usage: server-jets-test.py <path-to-TDVServer>
"""
import importlib.util
import os
import queue
import struct
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("mp", os.path.join(HERE, "server-multiplayer-test.py"))
mp = importlib.util.module_from_spec(spec)
spec.loader.exec_module(mp)
spec = importlib.util.spec_from_file_location("acc", os.path.join(HERE, "server-accounts-test.py"))
acc = importlib.util.module_from_spec(spec)
spec.loader.exec_module(acc)
spec = importlib.util.spec_from_file_location("ac", os.path.join(HERE, "server-anticheat-test.py"))
ac = importlib.util.module_from_spec(spec)
spec.loader.exec_module(ac)

CMD_JOIN_FFA = 9
CMD_JET_TYPE = 49
JET_TYPES_FLAG = 65536
ORIGINAL, F15, A10 = 0, 1, 3
s = mp.dotnet_string


def jets_heard(player, seconds=1.5):
    """Every cmd_jetType the player got: {tag: jet id}."""
    heard = {}
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 2 and f[0] == 1 and f[1] == CMD_JET_TYPE:
            tag, pos = mp.read_dotnet_string(f, 2)
            heard[tag] = f[pos]
    return heard


def pick(player, jet):
    player.send(mp.command(CMD_JET_TYPE, bytes([jet])))


def join(player):
    player.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0)))


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-jets-")
    proc, output = acc.start_server(binary, port, data_dir)
    try:
        alice = mp.Player(port, "Alice", "alicepw1")
        assert alice.flags & JET_TYPES_FLAG, "the server doesn't say it passes on jet types"
        pick(alice, A10)
        join(alice)
        time.sleep(1)
        alice.drain()

        print("A newer game hears which jet the others fly, both ways")
        carol = mp.Player(port, "Carol", "carolpw1")
        pick(carol, F15)
        join(carol)
        carol_heard = jets_heard(carol)
        assert carol_heard.get(alice.tag) == A10, "Carol wasn't told Alice flies the A-10: %r" % carol_heard
        alice_heard = jets_heard(alice)
        assert alice_heard.get(carol.tag) == F15, "Alice wasn't told Carol flies the F-15: %r" % alice_heard

        print("An older game gets nothing new, and counts as the original jet to the others")
        bob = mp.Player(port, "Bob", "bobpw123")
        join(bob)
        assert not jets_heard(bob), "an older game was sent cmd_jetType"
        assert jets_heard(alice, 1).get(bob.tag) == ORIGINAL, "Bob (older game) didn't count as the original jet"

        print("An unknown jet id counts as the original jet")
        dave = mp.Player(port, "Dave", "davepw12")
        pick(dave, 200)
        join(dave)
        assert jets_heard(alice).get(dave.tag) == ORIGINAL, "an unknown jet id was passed on"

        print("The anti-cheat allows each jet's own missile load")
        carol.send(ac.update(carol.tag, x=10, y=10, z=10000, speed=600, lock=alice.tag, fire=[ac.MISSILE] * 10))
        assert not ac.logged(output, "Carol fired weapon"), "the F-15's 10 missiles were reported"
        alice.send(ac.update(alice.tag, x=12, y=12, z=9000, speed=400, lock=carol.tag, fire=[ac.MISSILE] * 9))
        assert ac.logged(output, "Alice fired weapon 1 9 times"), "9 missiles from an A-10 (it carries 4, limit 8) weren't reported"

        for p in (alice, bob, carol, dave):
            p.sock.close()
        time.sleep(0.5)
        acc.stop(proc, output)
        print("Jet types test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


if __name__ == "__main__":
    main()
