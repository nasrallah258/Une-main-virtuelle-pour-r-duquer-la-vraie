import asyncio
import websockets
from random import randint
import socket
import struct
import json

import websocket_server

server_socket = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
server_socket.bind(("127.0.0.1", 10000))
server_socket.setblocking(False)

connected_websocket = set()
connected_glove = set()

session = websocket_server.Session()

udp_buffer = b""

"""Gets all the position data waiting from unity"""
async def get_unity_data():
    global udp_buffer
    while True:
        try:
            data, addr = server_socket.recvfrom(32768)
            connected_glove.add(addr)

        except (BlockingIOError, ConnectionResetError): 
            break

        else:
            udp_buffer += data
            for index, c in enumerate(udp_buffer):
                if c == 0: #we use a null caracter to signify the end of a packet
                    session.update(json.loads(udp_buffer[:index].decode()))
                    udp_buffer = udp_buffer[index+1:]
                    break

            else: #we have no more data to analyze
                break

"""Gets all the websockets packets waiting to be sent"""
async def send_data_websocket():
    while True:
        msg = session.to_send_websocket()
        if not msg: #if there not more data to send 
            break

        for ws in connected_websocket.copy():
            try:
                await ws.send(msg)

            except websockets.exceptions.ConnectionClosedOK: #if a connection was closed
                connected_websocket.discard(ws)

"""Gets all the unity packets waiting to be sent"""
async def send_data_unity():
    while True:
        msg = session.to_send_unity()
        if not msg:
            break

        for addr in connected_glove:
            server_socket.sendto(msg.encode(), addr)

"""Gets the data from unity, and sends all the other data"""
async def main_loop():
    print("Server set up!")
    while True:
        await get_unity_data()
        session.process_data()
        await send_data_unity()
        await send_data_websocket()
        await asyncio.sleep(0.01)

"""This gets the data from the websocket"""
async def websocket_handler(websocket):
    connected_websocket.add(websocket)
    try:
        async for message in websocket:
            session.handle_message_webpage(json.loads(message))

    finally:
        connected_websocket.discard(websocket)

async def main():
    # Start background task
    asyncio.create_task(main_loop())

    # Start websocket server
    async with websockets.serve(websocket_handler, "localhost", 8765):
        await asyncio.Future()  # run forever

asyncio.run(main())