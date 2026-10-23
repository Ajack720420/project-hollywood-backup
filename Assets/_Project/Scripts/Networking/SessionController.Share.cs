using System;
using System.Net;
using System.Net.Sockets;

namespace ProjectHollywood.Networking
{
    public partial class SessionController
    {
        private string _cachedLanAddress;
        public string ShareableJoinInfo
        {
            get
            {
                if(ActiveService==null)return "";
                return ActiveService.Mode==SessionMode.MultiplayerRelay?"Join code: "+CopyableJoinCode:CopyableJoinCode;
            }
        }

        /// <summary>What a friend enters under JOIN GAME: the relay code, or the endpoint with loopback swapped for this PC's LAN address.</summary>
        public string CopyableJoinCode => ActiveService==null?"":ShareableCode(ActiveService.Mode,ActiveJoinCodeOrAddress,LanAddress);

        public static string ShareableCode(SessionMode mode,string endpoint,Func<string> lanAddress)
        {
            endpoint=endpoint?.Trim()??"";
            if(mode==SessionMode.MultiplayerRelay||!endpoint.StartsWith("127.0.0.1:"))return endpoint;
            return lanAddress()+endpoint.Substring(endpoint.IndexOf(':'));
        }

        private string LanAddress()
        {
            if(_cachedLanAddress==null)
            {
                _cachedLanAddress="127.0.0.1";
                try {foreach(var address in Dns.GetHostAddresses(Dns.GetHostName()))
                    if(address.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(address)&&!address.ToString().StartsWith("169.254."))
                    {_cachedLanAddress=address.ToString();break;}}
                catch(SocketException) { }
                // Android calls itself "localhost", so the lookup finds only loopback there; ask which address the system
                // would send from instead.
                if(_cachedLanAddress=="127.0.0.1")_cachedLanAddress=RoutedLanAddress()??_cachedLanAddress;
            }
            return _cachedLanAddress;
        }

        // A UDP "connect" only picks the outgoing interface; it sends nothing.
        private static string RoutedLanAddress()
        {
            try
            {
                using(var socket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp))
                {
                    socket.Connect("8.8.8.8",65530);
                    if(socket.LocalEndPoint is IPEndPoint local&&!IPAddress.IsLoopback(local.Address)&&!local.Address.ToString().StartsWith("169.254."))
                        return local.Address.ToString();
                }
            }
            catch(SocketException) { }
            return null;
        }
    }
}
