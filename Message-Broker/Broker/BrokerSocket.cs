using System.Net;
using System.Net.Sockets;
using Common;

namespace Broker;

public class BrokerSocket
{
    private const int CONNECTIONS_LIMIT = 8;

    private Socket _socket;
    
    public BrokerSocket()
    {
        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    }

    public void Start(string ip, int port)
    {
        _socket.Bind(new IPEndPoint(IPAddress.Parse(ip), port));
        _socket.Listen(CONNECTIONS_LIMIT);
        Accept();
    }

    private void Accept()
    {
        _socket.BeginAccept(AcceptedCallback, null);
    }
    
    private void AcceptedCallback(IAsyncResult asyncResult)
    {
        ConnectionInfo connection = new ConnectionInfo();

        try
        {
            connection.Socket = _socket.EndAccept(asyncResult);
            connection.Address = connection.Socket.RemoteEndPoint.ToString();
            Console.WriteLine($"Client connected: {connection.Address}");
        
            connection.Socket.BeginReceive(connection.Data, 0, connection.Data.Length,
                SocketFlags.None, ReceiveCallback, connection);
        }
        catch (ObjectDisposedException)
        {
            Console.WriteLine("Socket was disposed after connection accepted");
        }
        catch (Exception e)
        {
            Console.WriteLine($"Can't accept connection: {e.Message}");
            connection.Socket?.Close();
        }
        finally
        {
            Accept();
        }
    }

    private void ReceiveCallback(IAsyncResult asyncResult)
    {
        ConnectionInfo connection = asyncResult.AsyncState as ConnectionInfo;

        // Check if connection is still valid
        if (connection?.Socket == null || !connection.Socket.Connected)
        {
            Console.WriteLine("Connection is null or disconnected, skipping receive callback");
            return;
        }

        try
        {
            SocketError response;
            int buffSize = connection.Socket.EndReceive(asyncResult, out response);

            if (response == SocketError.Success && buffSize > 0)
            {
                byte[] payload = new byte[buffSize];
                Array.Copy(connection.Data, payload, payload.Length);
                
                PayloadHandler.Handle(payload, connection);
                
                // Only continue receiving if socket is still connected
                if (connection.Socket.Connected)
                {
                    connection.Socket.BeginReceive(connection.Data, 0, connection.Data.Length, 
                        SocketFlags.None, ReceiveCallback, connection);
                }
                else
                {
                    Console.WriteLine($"Socket disconnected: {connection.Address}");
                    ConnectionsStorage.Remove(connection.Address);
                    connection.Socket.Close();
                }
            }
            else if (buffSize == 0)
            {
                // Client disconnected gracefully
                Console.WriteLine($"Client disconnected: {connection.Address}");
                ConnectionsStorage.Remove(connection.Address);
                connection.Socket.Close();
            }
            else
            {
                Console.WriteLine($"Socket error: {response}");
                ConnectionsStorage.Remove(connection.Address);
                connection.Socket.Close();
            }
        }
        catch (ObjectDisposedException)
        {
            // Socket was disposed, this is normal during shutdown
            Console.WriteLine($"Socket disposed for: {connection.Address}");
            ConnectionsStorage.Remove(connection.Address);
        }
        catch (SocketException se)
        {
            Console.WriteLine($"Socket error for {connection.Address}: {se.SocketErrorCode} - {se.Message}");
            ConnectionsStorage.Remove(connection.Address);
            connection.Socket?.Close();
        }
        catch (Exception e)
        {
            Console.WriteLine($"Error receiving data from {connection.Address}: {e.Message}");
            ConnectionsStorage.Remove(connection.Address);
            connection.Socket?.Close();
        }
    }
}
