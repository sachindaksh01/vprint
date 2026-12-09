using System;
using System.Net;

namespace SunderImpose;

public sealed class ChatPeer
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string AvatarHash { get; set; } = "";

	public IPAddress Address { get; set; } = IPAddress.Loopback;

	public int TcpPort { get; set; }

	public DateTime LastSeenUtc { get; set; }

	public DateTime RemoteSeenUtc { get; set; }

	public DateTime SeenAnyUtc { get; set; }

	public string PubKey { get; set; } = "";

	public bool KeyChanged { get; set; }

	public string OwnerId { get; set; } = "";

	public string Person
	{
		get
		{
			if (OwnerId.Length <= 0)
			{
				return Id;
			}
			return OwnerId;
		}
	}

	public bool IsCompanion => OwnerId.Length > 0;

	public bool LanOnline => DateTime.UtcNow - LastSeenUtc < TimeSpan.FromSeconds(12L);

	public bool RemoteOnline => DateTime.UtcNow - RemoteSeenUtc < TimeSpan.FromSeconds(90L);

	public bool Online
	{
		get
		{
			if (!LanOnline)
			{
				return RemoteOnline;
			}
			return true;
		}
	}

	public bool E2E => AllKeyed ?? (PubKey.Length > 0);

	public int Devices { get; set; } = 1;

	public bool? AllKeyed { get; set; }
}
