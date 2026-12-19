namespace CorridorSync.Domain.Enums;

public enum JournalType { TopUp, EscrowHold, CustomsSettlement, Reversal }
public enum LedgerBucket { Available, HeldEscrow, CustomsPayable, SimulationFunding }
public enum EntryDirection { Debit = -1, Credit = 1 }
