using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Optimizer {
    internal static class PingerHelper {
        internal static string[] DNSOptions =
        {
            "Automatic",
            "Cloudflare",
            "OpenDNS",
            "Quad9",
            "Google",
            "AlternateDNS",
            "Adguard",
            "CleanBrowsing",
            "CleanBrowsing (adult filter)"
        };

        internal static string[] GoogleDNSv4 = { "8.8.8.8", "8.8.4.4" };
        internal static string[] GoogleDNSv6 = { "2001:4860:4860::8888", "2001:4860:4860::8844" };

        internal static string[] OpenDNSv4 = { "208.67.222.222", "208.67.220.220" };
        internal static string[] OpenDNSv6 = { "2620:0:ccc::2", "2620:0:ccd::2" };

        internal static string[] CloudflareDNSv4 = { "1.1.1.1", "1.0.0.1" };
        internal static string[] CloudflareDNSv6 = { "2606:4700:4700::1111", "2606:4700:4700::1001" };

        internal static string[] Quad9DNSv4 = { "9.9.9.9", "149.112.112.112" };
        internal static string[] Quad9DNSv6 = { "2620:fe::fe", string.Empty };

        internal static string[] CleanBrowsingDNSv4 = { "185.228.168.168", "185.228.168.169" };
        internal static string[] CleanBrowsingDNSv6 = { "2a0d:2a00:1::", "2a0d:2a00:2::" };

        internal static string[] CleanBrowsingAdultDNSv4 = { "185.228.168.10", "185.228.168.11" };
        internal static string[] CleanBrowsingAdultDNSv6 = { "2a0d:2a00:1::1", "2a0d:2a00:2::1" };

        internal static string[] AlternateDNSv4 = { "76.76.19.19", "76.223.122.150" };
        internal static string[] AlternateDNSv6 = { "2602:fcbc::ad", "2602:fcbc:2::ad" };

        internal static string[] AdguardDNSv4 = { "94.140.14.14", "94.140.15.15" };
        internal static string[] AdguardDNSv6 = { "2a10:50c0::ad1:ff", "2a10:50c0::ad2:ff" };

        internal static Ping pinger = new Ping();

        internal static bool ShowHiddenAdapters = false;
        internal static NetworkInterface[] NetworkAdapters = GetActiveNetworkAdapters();

        static IPAddress addressToPing;

        internal static NetworkInterface[] GetActiveNetworkAdapters()
        {
            try
            {
                if (ShowHiddenAdapters) NetworkAdapters = NetworkInterface.GetAllNetworkInterfaces();

                if (!ShowHiddenAdapters) NetworkAdapters = NetworkInterface.GetAllNetworkInterfaces().Where(
                    a => a.OperationalStatus == OperationalStatus.Up &&
                    (a.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || a.NetworkInterfaceType == NetworkInterfaceType.Ethernet) &&
                    a.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily.ToString() == "InterNetwork")).ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogError("PingerHelper.GetActiveNetworkAdapters", ex.Message, ex.StackTrace);
                return null;
            }

            return NetworkAdapters;
        }

        internal static IEnumerable<string> GetDNSFromNetworkAdapter(NetworkInterface nic)
        {
            try
            {
                return nic.GetIPProperties().DnsAddresses.Select(z => z.ToString());
            }
            catch (Exception ex)
            {
                Logger.LogError("PingerHelper.GetDNSFromNetworkAdapter", ex.Message, ex.StackTrace);
                return null;
            }
        }

        internal static bool SetDNS(string nic, string[] dnsv4, string[] dnsv6)
        {
            return RunDnsActivity("Set DNS servers", nic, () => ApplyDnsServers(nic, dnsv4, dnsv6));
        }

        internal static bool ResetDefaultDNS(string nic)
        {
            return RunDnsActivity("Reset DNS servers", nic, () => ResetDnsServers(nic));
        }

        internal static bool ResetDefaultDNSForAllNICs()
        {
            return RunDnsActivity("Reset DNS servers for all adapters", "All active network adapters", () =>
            {
                NetworkInterface[] adapters = NetworkAdapters;
                if (adapters == null || adapters.Length == 0)
                    throw new InvalidOperationException("No active network adapters are available.");

                bool succeeded = true;
                foreach (NetworkInterface adapter in adapters)
                    succeeded &= ResetDnsServers(adapter.Name);
                return succeeded;
            });
        }

        internal static bool SetDNSForAllNICs(string[] dnsv4, string[] dnsv6)
        {
            return RunDnsActivity("Set DNS servers for all adapters", "All active network adapters", () =>
            {
                NetworkInterface[] adapters = NetworkAdapters;
                if (adapters == null || adapters.Length == 0)
                    throw new InvalidOperationException("No active network adapters are available.");

                bool succeeded = true;
                foreach (NetworkInterface adapter in adapters)
                    succeeded &= ApplyDnsServers(adapter.Name, dnsv4, dnsv6);
                return succeeded;
            });
        }

        static bool RunDnsActivity(string operation, string adapterName, Func<bool> action)
        {
            string source = ActivityLogService.IsRecording ? "Programmatic" : "Manual";
            ActivityLogScope activity = ActivityLogService.BeginGroup(
                "network.dns." + (operation.StartsWith("Reset", StringComparison.OrdinalIgnoreCase) ? "reset" : "set"),
                operation,
                "Updated DNS server configuration for " + adapterName + ".",
                "Network",
                source);
            Exception failure = null;

            try
            {
                ActivityLogService.MarkNonRestorable("DNS configuration", adapterName,
                    "DNS settings are changed through netsh. The previous per-adapter IPv4 and IPv6 configuration is not fully snapshotted for automatic restoration.");
                bool succeeded = action();
                if (!succeeded)
                {
                    failure = new InvalidOperationException("One or more DNS configuration commands failed.");
                    ActivityLogService.MarkFailure(operation, failure.Message);
                }
                return succeeded;
            }
            catch (Exception ex)
            {
                failure = ex;
                ActivityLogService.MarkFailure(operation, ex.Message);
                Logger.LogError("PingerHelper." + operation, ex.Message, ex.StackTrace);
                return false;
            }
            finally
            {
                if (activity != null) activity.Complete(failure);
            }
        }

        static bool ApplyDnsServers(string nic, string[] dnsv4, string[] dnsv6)
        {
            ValidateAdapterName(nic);
            string[] ipv4 = ValidateDnsServers(dnsv4, AddressFamily.InterNetwork, "IPv4");
            string[] ipv6 = ValidateDnsServers(dnsv6, AddressFamily.InterNetworkV6, "IPv6");

            bool succeeded = true;
            succeeded &= ApplyDnsServerFamily(nic, "ipv4", ipv4);
            succeeded &= ApplyDnsServerFamily(nic, "ipv6", ipv6);
            return succeeded;
        }

        static bool ApplyDnsServerFamily(string nic, string family, string[] addresses)
        {
            string interfaceName = "name=\"" + nic + "\"";
            Utilities.ProcessExecutionResult primary = Utilities.RunProcess(
                Utilities.SystemToolPath("netsh.exe"),
                "interface", family, "set", "dnsservers", interfaceName,
                "source=static", "address=" + addresses[0], "register=primary", "validate=no");
            if (!primary.Succeeded) return false;

            if (addresses.Length > 1)
            {
                Utilities.ProcessExecutionResult alternate = Utilities.RunProcess(
                    Utilities.SystemToolPath("netsh.exe"),
                    "interface", family, "add", "dnsservers", interfaceName,
                    "address=" + addresses[1], "index=2", "validate=no");
                return alternate.Succeeded;
            }

            return true;
        }

        static bool ResetDnsServers(string nic)
        {
            ValidateAdapterName(nic);
            string interfaceName = "name=\"" + nic + "\"";
            Utilities.ProcessExecutionResult ipv4 = Utilities.RunProcess(
                Utilities.SystemToolPath("netsh.exe"),
                "interface", "ipv4", "set", "dnsservers", interfaceName, "source=dhcp");
            Utilities.ProcessExecutionResult ipv6 = Utilities.RunProcess(
                Utilities.SystemToolPath("netsh.exe"),
                "interface", "ipv6", "set", "dnsservers", interfaceName, "source=dhcp");
            return ipv4.Succeeded && ipv6.Succeeded;
        }

        static void ValidateAdapterName(string nic)
        {
            if (string.IsNullOrWhiteSpace(nic) || nic.Length > 256 || nic.Any(char.IsControl) || nic.IndexOf('"') >= 0)
                throw new ArgumentException("The selected network adapter name is invalid.", "nic");
        }

        static string[] ValidateDnsServers(string[] addresses, AddressFamily family, string familyName)
        {
            if (addresses == null || addresses.Length == 0 || addresses.Length > 2 || string.IsNullOrWhiteSpace(addresses[0]))
                throw new ArgumentException("At least one " + familyName + " DNS server is required.", "addresses");

            string[] validated = addresses.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).ToArray();
            if (validated.Length == 0 || validated.Length > 2)
                throw new ArgumentException("The " + familyName + " DNS server list is invalid.", "addresses");

            foreach (string value in validated)
            {
                IPAddress address;
                if (!IPAddress.TryParse(value, out address) || address.AddressFamily != family)
                    throw new ArgumentException("'" + value + "' is not a valid " + familyName + " address.", "addresses");
            }

            return validated;
        }

        internal static bool FlushDNSCache()
        {
            ActivityLogScope activity = ActivityLogService.BeginGroup(
                "network.dns.flush", "Flush DNS cache", "Cleared the local DNS resolver cache.", "Network",
                ActivityLogService.IsRecording ? "Programmatic" : "Manual");
            Exception failure = null;
            try
            {
                Utilities.ProcessExecutionResult result = Utilities.RunProcess(Utilities.SystemToolPath("ipconfig.exe"), "/flushdns");
                if (!result.Succeeded)
                {
                    failure = new InvalidOperationException(result.FailureMessage);
                    ActivityLogService.MarkFailure("Flush DNS cache", result.FailureMessage);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                failure = ex;
                ActivityLogService.MarkFailure("Flush DNS cache", ex.Message);
                Logger.LogError("PingerHelper.FlushDNSCache", ex.Message, ex.StackTrace);
                return false;
            }
            finally
            {
                if (activity != null) activity.Complete(failure);
            }
        }

        internal static PingReply PingHost(string nameOrAddress)
        {
            PingReply reply;
            try
            {
                addressToPing = Dns.GetHostAddresses(nameOrAddress).First(address => address.AddressFamily == AddressFamily.InterNetwork);

                reply = pinger.Send(addressToPing);
                return reply;
            }
            catch
            {
                return null;
            }
        }

        // It uses the InternalDNS setting for this
        internal static bool IsInternetAvailable()
        {
            const int timeout = 1000;
            string host = OptionsHelper.CurrentOptions.InternalDNS ?? Constants.INTERNAL_DNS;

            var ping = new Ping();
            var buffer = new byte[32];
            var pingOptions = new PingOptions();

            try
            {
                var reply = ping.Send(host, timeout, buffer, pingOptions);
                return (reply != null && reply.Status == IPStatus.Success);
            }
            catch (Exception)
            {
                return false;
            }
        }

        //internal static string PortScan(string IP, int port)
        //{
        //    IPAddress ipAddress = IPAddress.Parse(IP);
        //    IPEndPoint endPoint = new IPEndPoint(ipAddress, port);
        //    Socket sock = null;

        //    try
        //    {
        //        sock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        //        IAsyncResult result = sock.BeginConnect(endPoint, null, null);
        //        bool success = result.AsyncWaitHandle.WaitOne(100, true);
        //        if (sock.Connected)
        //        {
        //            sock.EndConnect(result);
        //            return $"{port} - [✓]";
        //        }
        //        else
        //        {
        //            return $"{port} - [×]";
        //        }


        //    }
        //    catch
        //    {
        //        return $"{port} - [×]";
        //    }
        //    finally
        //    {
        //        if (sock != null) sock.Close();
        //    }
        //}
    }
}
