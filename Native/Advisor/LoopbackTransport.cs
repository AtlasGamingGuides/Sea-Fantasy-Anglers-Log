using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Globalization;

namespace SeaFantasySellAdvisor {
    // Only connects to the fixed loopback tracker endpoint. No proxy, TLS changes,
    // redirect handling, game API calls, external networking or writes.
    public static class LoopbackTransport {
        const int Port=17654, Timeout=2500, MaxBody=262144;
        static readonly byte[] Request=Encoding.ASCII.GetBytes(
            "GET /api/advisor/native HTTP/1.0\r\nHost: 127.0.0.1:17654\r\n"+
            "X-Sea-Fantasy-Tracker: 1\r\nAccept: application/json\r\nConnection: close\r\n\r\n");
        static readonly byte[] FarmRequest=Encoding.ASCII.GetBytes("GET /api/farm HTTP/1.0\r\nHost: 127.0.0.1:17654\r\nX-Sea-Fantasy-Tracker: 1\r\nAccept: application/json\r\nConnection: close\r\n\r\n");
        public static string Get() { return Get(Request); }
        public static string GetFarm() { return Get(FarmRequest); }
        public static void SendFarmLive(string json) {
            var body=Encoding.UTF8.GetBytes(json);
            var head=Encoding.ASCII.GetBytes("POST /api/farm/live HTTP/1.0\r\nHost: 127.0.0.1:17654\r\nX-Sea-Fantasy-Tracker: 1\r\nContent-Type: application/json\r\nContent-Length: "+body.Length.ToString(CultureInfo.InvariantCulture)+"\r\nConnection: close\r\n\r\n");
            var req=new byte[head.Length+body.Length]; Buffer.BlockCopy(head,0,req,0,head.Length);Buffer.BlockCopy(body,0,req,head.Length,body.Length);Get(req);
        }
        static string Get(byte[] request) {
            using(var client=new TcpClient(AddressFamily.InterNetwork)) {
                var pending=client.BeginConnect(IPAddress.Loopback,Port,null,null);
                using(var handle=pending.AsyncWaitHandle) {
                    if(!handle.WaitOne(Timeout))throw new IOException("Tracker connection timed out");
                    client.EndConnect(pending);
                }
                client.ReceiveTimeout=Timeout; client.SendTimeout=Timeout;
                using(var stream=client.GetStream()) {
                    stream.Write(request,0,request.Length);
                    var header=new MemoryStream();
                    int tail=0;
                    while(header.Length<16384) {
                        int b=stream.ReadByte();
                        if(b<0)throw new IOException("Incomplete tracker response");
                        header.WriteByte((byte)b); tail=(tail<<8)|b;
                        if(tail==0x0d0a0d0a)break;
                    }
                    if(tail!=0x0d0a0d0a)throw new IOException("Tracker headers too large");
                    string[] lines=Encoding.ASCII.GetString(header.ToArray()).Split(new[]{"\r\n"},StringSplitOptions.None);
                    var status=lines[0].Split(' ');
                    if(status.Length<2 || status[1]!="200")throw new IOException("Tracker HTTP "+(status.Length>1?status[1]:"unknown"));
                    int length=-1;
                    foreach(string line in lines) {
                        int colon=line.IndexOf(':');
                        if(colon>0 && line.Substring(0,colon).Equals("Content-Length",StringComparison.OrdinalIgnoreCase)) {
                            if(!Int32.TryParse(line.Substring(colon+1).Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out length))
                                throw new IOException("Invalid tracker response length");
                        }
                    }
                    if(length<1 || length>MaxBody)throw new IOException("Invalid tracker response size");
                    byte[] body=new byte[length]; int offset=0;
                    while(offset<length) {
                        int n=stream.Read(body,offset,length-offset);
                        if(n==0)throw new IOException("Incomplete tracker JSON");
                        offset+=n;
                    }
                    return new UTF8Encoding(false,true).GetString(body);
                }
            }
        }
    }
}
