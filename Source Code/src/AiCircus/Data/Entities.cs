namespace AiCircus.Data;

public class Project
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>A reusable agent personality. It has no role: every registration picks one.</summary>
public class Identity
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Personality { get; set; } = "";
    public string CommunicationStyle { get; set; } = "";
    public string Behavior { get; set; } = "";
    public bool IsArchived { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class Item
{
    public string Key { get; set; } = "";
    public string ProjectKey { get; set; } = "";
    public string Type { get; set; } = "";
    public int Seq { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>";auth;api;" or empty.</summary>
    public string Tags { get; set; } = "";
    /// <summary>";Developer;Tester;" or empty for everyone.</summary>
    public string Roles { get; set; } = "";
    /// <summary>A rule: the one agent identity it applies to. A message: its recipient. Null for every agent.</summary>
    public int? IdentityId { get; set; }
    /// <summary>A disabled rule is kept but no agent receives it.</summary>
    public bool IsActive { get; set; } = true;
    /// <summary>Soft delete, so a key is never given out twice.</summary>
    public bool IsDeleted { get; set; }
    /// <summary>Messages only: when and by whom it was first answered.</summary>
    public DateTime? RepliedAt { get; set; }
    public string? RepliedBy { get; set; }
    public int Version { get; set; }
    public string CreatedBy { get; set; } = "";
    public string CreatedWith { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
    public List<ItemVersion> Versions { get; set; } = [];
    public List<Section> Sections { get; set; } = [];
}

public class ItemVersion
{
    public string ItemKey { get; set; } = "";
    public int Version { get; set; }
    public string Content { get; set; } = "";
    public string ChangedBy { get; set; } = "";
    public string ChangedWith { get; set; } = "";
    public DateTime ChangedAt { get; set; }
}

public class Section
{
    public string ItemKey { get; set; } = "";
    public int Order { get; set; }
    public string HeadingPath { get; set; } = "";
    public byte Level { get; set; }
    public bool IsContinuation { get; set; }
    public string Content { get; set; } = "";
}

/// <summary>
/// One conversation of an agent. Id is "name#random". While ReleasedAt is null it holds its identity.
/// </summary>
public class AgentSession
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Tool { get; set; } = "";
    public string Role { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int? IdentityId { get; set; }
    public string ProjectKey { get; set; } = "";
    /// <summary>Personality, responsibilities and rules as they were at assignment time.</summary>
    public string ContextJson { get; set; } = "";
    public DateTime LastSeenAt { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public string ReleaseReason { get; set; } = "";
}

public class Role
{
    public string Name { get; set; } = "";
    public int Order { get; set; }
    public string Responsibilities { get; set; } = "";
}

/// <summary>How far a user has seen the notifications of a role. Project "" means all projects.</summary>
public class NotificationCursor
{
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public string Project { get; set; } = "";
    public DateTime SeenUntil { get; set; }
}

/// <summary>A section of one item version that an agent has received.</summary>
public class AgentRead
{
    public string AgentId { get; set; } = "";
    public string ItemKey { get; set; } = "";
    public int Version { get; set; }
    public int Order { get; set; }
    public DateTime ReadAt { get; set; }
}

/// <summary>An item version whose headline reached a user as a notification. Not a read of the content.</summary>
public class NotificationDelivery
{
    public string Name { get; set; } = "";
    public string ItemKey { get; set; } = "";
    public int Version { get; set; }
    public DateTime DeliveredAt { get; set; }
}

public class Activity
{
    public long Id { get; set; }
    public DateTime Time { get; set; }
    public string User { get; set; } = "";
    public string Agent { get; set; } = "";
    public string Tool { get; set; } = "";
    public string? ItemKey { get; set; }
    public string? Query { get; set; }
    public int? ResultCount { get; set; }
    public int ResponseBytes { get; set; }
    public string Outcome { get; set; } = "";
}

/// <summary>
/// A rule sits in exactly one of the three tables below: its agent's, else its roles', else its project's
/// ("ALL" included). A trigger on Items fills them, so the application only reads them.
/// </summary>
public class AgentRule
{
    public string ItemKey { get; set; } = "";
    public int IdentityId { get; set; }
    public string ProjectKey { get; set; } = "";
}

public class RoleRule
{
    public string ItemKey { get; set; } = "";
    public string Role { get; set; } = "";
    public string ProjectKey { get; set; } = "";
}

public class ProjectRule
{
    public string ItemKey { get; set; } = "";
    public string ProjectKey { get; set; } = "";
}
