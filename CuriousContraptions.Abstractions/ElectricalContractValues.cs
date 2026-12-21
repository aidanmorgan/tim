namespace CuriousContraptions.Abstractions.Electrical;

/// <summary>The declared law of a supplied two-input gate. And and Or are monotone; Nand, Nor and Xor are not, so none of them
/// may sit on a directed electrical cycle.</summary>
public enum LogicGateOperation : byte { And = 0, Nand = 1, Nor = 2, Or = 3, Xor = 4 }
