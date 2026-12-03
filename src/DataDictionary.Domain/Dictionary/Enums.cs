namespace DataDictionary.Domain.Dictionary;

public enum ObjectType
{
    MasterData,
    Transactional,
    Canonical,
}

public enum LifecycleStatus
{
    Active,
    Deprecated,
    Retired,
}

public enum RevisionState
{
    Draft,
    Proposed,
    Approved,
    Superseded,
}

public enum OwnerRole
{
    Owner,
    Steward,
    Custodian,
    Stakeholder,
}

public enum PrincipalType
{
    User,
    Group,
    External,
}
