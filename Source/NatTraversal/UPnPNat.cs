using System;
using System.Collections;
using System.Net;
using NatTraversal.Interop;
using RatioMaster;

namespace NatTraversal;

public class UPnPNat
{
	private UPnPNAT uPnpNat;

	private MainForm _mainForm;

	public bool Enabled;

	public ArrayList PortMappings
	{
		get
		{
			if (uPnpNat == null)
			{
				return null;
			}
			ArrayList arrayList = new ArrayList();
			int count = uPnpNat.StaticPortMappingCollection.Count;
			IEnumerator enumerator = uPnpNat.StaticPortMappingCollection.GetEnumerator();
			enumerator.Reset();
			for (int i = 0; i <= count; i++)
			{
				IStaticPortMapping staticPortMapping = null;
				try
				{
					if (enumerator.MoveNext())
					{
						staticPortMapping = (IStaticPortMapping)enumerator.Current;
					}
				}
				catch
				{
				}
				if (staticPortMapping != null)
				{
					arrayList.Add(new PortMappingInfo(staticPortMapping.Description, staticPortMapping.Protocol.ToUpper(), staticPortMapping.InternalClient, staticPortMapping.InternalPort, IPAddress.Parse(staticPortMapping.ExternalIPAddress), staticPortMapping.ExternalPort, staticPortMapping.Enabled));
				}
			}
			return arrayList;
		}
	}

	public UPnPNat(MainForm mainForm)
	{
		_mainForm = mainForm;
		try
		{
			UPnPNAT uPnPNAT = (UPnPNAT)new UPnPNATCreator();
			if (uPnPNAT.NATEventManager != null && uPnPNAT.StaticPortMappingCollection != null)
			{
				uPnpNat = uPnPNAT;
			}
		}
		catch (Exception ex)
		{
			_mainForm.AddLogLine("Error initializing UPnP Nat : " + ex.Message);
		}
		if (uPnpNat == null)
		{
			_mainForm.AddLogLine("No configurable UPnP Nat is available");
		}
		else
		{
			Enabled = true;
		}
	}

	internal IDisposable TryMapTcpPort(IPAddress address, int port)
	{
		if (!Enabled)
		{
			return null;
		}
		try
		{
			return TryMapTcpPort(uPnpNat.StaticPortMappingCollection, address, port, _mainForm.AddLogLine);
		}
		catch (Exception ex)
		{
			_mainForm.AddLogLine("Warning: could not read UPnP mappings: " + ex.Message);
			return null;
		}
	}

	internal static IDisposable TryMapTcpPort(IStaticPortMappingCollection mappings, IPAddress address, int port, Action<string> log)
	{
		const string protocol = "TCP";
		string host = address.ToString();
		string tag = "RatioMaster-" + Guid.NewGuid().ToString("N");
		bool Matches(IStaticPortMapping entry) =>
			entry != null && entry.ExternalPort == port && entry.InternalPort == port &&
			entry.Protocol == protocol && entry.InternalClient == host && entry.Description == tag && entry.Enabled;

		try
		{
			// A router may replace an existing entry on Add. Skip any port we cannot verify is free.
			if (mappings.Count != 0 && mappings[port, protocol] != null)
			{
				log("UPnP port already mapped. Leaving it unchanged.");
				return null;
			}
			if (!Matches(mappings.Add(port, protocol, port, host, true, tag)))
			{
				log("Warning: could not confirm UPnP mapping ownership.");
				return null;
			}
		}
		catch (Exception ex)
		{
			log("Warning: UPnP mapping failed: " + ex.Message);
			return null;
		}

		return new MappingLease(() =>
		{
			try
			{
				if (Matches(mappings[port, protocol]))
				{
					mappings.Remove(port, protocol);
				}
				else
				{
					log("Warning: UPnP mapping changed. Leaving it unchanged.");
				}
			}
			catch (Exception ex)
			{
				log("Warning: UPnP cleanup failed: " + ex.Message);
			}
		});
	}

	private sealed class MappingLease(Action release) : IDisposable
	{
		private Action releaseOnce = release;

		public void Dispose() => System.Threading.Interlocked.Exchange(ref releaseOnce, null)?.Invoke();
	}
}
