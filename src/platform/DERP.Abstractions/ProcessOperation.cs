namespace DERP.Abstractions;

public sealed record ProcessOperation(string Verb, string Source, string Target, string Effect, DecisionGraph? Graph = null);
