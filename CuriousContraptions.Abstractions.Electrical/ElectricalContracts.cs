using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Abstractions.Electrical;

/// <summary>The Electrical domain's contract: a package that declares supply capabilities, in one graph of nodes, edges and port
/// bindings (Multi-Domain §1). It is the domain's only marker.</summary>
public interface ISupplyElement : IPuzzleElementDeclaration
{
    SupplyGraphDescriptor SupplyGraph { get; }
}
