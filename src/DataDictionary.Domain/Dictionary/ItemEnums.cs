namespace DataDictionary.Domain.Dictionary;

public enum Requirement
{
    Optional,
    Mandatory,
    Suppressed,
}

public enum PatternDialect
{
    Ecma,
    DotNet,
    Sql,
    Other,
}

public enum ProtectionTreatment
{
    None,
    Masked,
    Tokenised,
    Encrypted,
    Hashed,
}

public enum PiiCategory
{
    None,
    Name,
    Email,
    Phone,
    Address,
    NationalIdentifier,
    Financial,
    Other,
}

public enum SpecialCategory
{
    None,
    Health,
    Biometric,
    Genetic,
    RacialOrEthnicOrigin,
    PoliticalOpinion,
    ReligiousOrPhilosophicalBelief,
    TradeUnionMembership,
    SexLifeOrOrientation,
    CriminalOffence,
}
