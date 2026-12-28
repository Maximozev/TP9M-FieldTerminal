namespace FieldTerminal.Core;

/// <summary>Which mod the map on the PDA comes from.</summary>
public enum PdaMapFrom { DynamicMaps, Satellite }

public static class MapChoice
{
    /// <summary>The wanted one, or the other when that one cannot be used.</summary>
    /// <returns>Null: neither is installed. One that does not work only when there is no better one, so that the page can say why.</returns>
    public static PdaMapFrom? Of(PdaMapFrom wanted, bool hasDynamicMaps, bool dynamicMapsWorks, bool hasSatellite, bool satelliteWorks)
    {
        PdaMapFrom other = wanted == PdaMapFrom.Satellite ? PdaMapFrom.DynamicMaps : PdaMapFrom.Satellite;
        bool Has(PdaMapFrom map) => map == PdaMapFrom.Satellite ? hasSatellite : hasDynamicMaps;
        bool Works(PdaMapFrom map) => Has(map) && (map == PdaMapFrom.Satellite ? satelliteWorks : dynamicMapsWorks);
        if (Works(wanted)) return wanted;
        if (Works(other)) return other;
        return Has(wanted) ? wanted : Has(other) ? other : null;
    }
}
