"""Loopback TCP forwarder: localhost:5101 -> the AppManager machine you name (AppManager on the Windows box).

    python3 -I tools/appmanager-forward.py --target <machine>:<port>   (the address is typed, never kept in this file, BRD-320)

Lets TrStudioApi use https://localhost:5101/ so the NFR-05 loopback-only
self-signed-cert relaxation applies, while AppManager actually runs on the LAN.
Pure byte relay - TLS passes through untouched.
"""
import argparse
import asyncio

_ARGS = argparse.ArgumentParser(description="Forward localhost:<listen port> to the AppManager machine.")
_ARGS.add_argument("--target", required=True, help="the AppManager machine and port, as <machine>:<port>")
_ARGS.add_argument("--listen-port", type=int, default=5101)
_PARSED = _ARGS.parse_args()
TARGET_HOST, _, _TARGET_PORT = _PARSED.target.rpartition(":")
TARGET_PORT, LISTEN_PORT = int(_TARGET_PORT), _PARSED.listen_port


async def pump(reader, writer):
    try:
        while True:
            data = await reader.read(65536)
            if not data:
                break
            writer.write(data)
            await writer.drain()
    except (ConnectionResetError, BrokenPipeError, asyncio.IncompleteReadError):
        pass
    finally:
        try:
            writer.close()
        except Exception:
            pass


async def handle(client_reader, client_writer):
    try:
        remote_reader, remote_writer = await asyncio.open_connection(TARGET_HOST, TARGET_PORT)
    except OSError:
        client_writer.close()
        return
    await asyncio.gather(pump(client_reader, remote_writer), pump(remote_reader, client_writer))


async def main():
    server = await asyncio.start_server(handle, "localhost", LISTEN_PORT)
    print(f"forwarding localhost:{LISTEN_PORT} -> {TARGET_HOST}:{TARGET_PORT}", flush=True)
    async with server:
        await server.serve_forever()


asyncio.run(main())
