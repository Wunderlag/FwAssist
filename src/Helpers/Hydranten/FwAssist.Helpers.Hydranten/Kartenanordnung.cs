namespace FwAssist.Helpers.Hydranten;

/// <summary>How the Hydrantenkarte lays out the map, the list of the nearest and a hydrant's card.</summary>
public enum Kartenanordnung
{
    /// <summary>The map above, and under it the list or the card in its place: a phone.</summary>
    Gestapelt,

    /// <summary>Beside the map the list or the card in its place: a phone held sideways.</summary>
    Seite,

    /// <summary>Beside the map the list and the card under it: a tablet held sideways.</summary>
    SeiteMitKarte,

    /// <summary>The map above, and under it the list beside the card: a tablet held upright.</summary>
    Spalten,
}
