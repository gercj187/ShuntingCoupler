namespace ShuntingCoupler.Multiplayer
{
	/// <summary>Einstieg: wird von ShuntingCoupler.dll nur aufgerufen, wenn die Multiplayer-Mod aktiv ist.</summary>
	public static class Entry
	{
		public static void Init() => Mp.Register(new Bridge());
	}
}
