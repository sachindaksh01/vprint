using System;
using System.Collections.Generic;
using System.Linq;

namespace SunderImpose;

internal static class ShopPeople
{
	public static List<(string Id, string Name)> All()
	{
		List<(string, string)> list = new List<(string, string)>();
		LanChat main = LanChat.Main;
		string me = CustNotes.Main?.Me ?? main?.SelfId ?? "";
		string item = CustNotes.Main?.MyName ?? main?.SelfName ?? "Me";
		if (me.Length > 0)
		{
			list.Add((me, item));
		}
		if (main != null)
		{
			foreach (ChatPeer item2 in main.Peers.Where((ChatPeer p) => !p.IsCompanion && p.Id != me).OrderBy((ChatPeer p) => p.Name, StringComparer.OrdinalIgnoreCase))
			{
				list.Add((item2.Id, (item2.Name.Length > 0) ? item2.Name : ("PC " + item2.Id.Substring(0, Math.Min(6, item2.Id.Length)))));
			}
		}
		return list;
	}
}
