using DynamicData.Binding;
using Cirrus.Models.Abstract.Primitives;
using Cirrus.Constants;

namespace Cirrus.LiveModels;

[Obsolete("Used only by the legacy user page.", DiagnosticId = LegacyApi.DiagnosticId)]
public partial class NavigatiableGroup(IEnumerable<INavigatiable> source) : ObservableCollectionExtended<INavigatiable>(source)
{
    public string GroupHeader
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            OnPropertyChanged(new(nameof(GroupHeader)));
        }
    } = string.Empty;
}