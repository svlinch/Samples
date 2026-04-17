using Firebase.Firestore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;

public interface IApplyTo<T>
{
    void Apply(T target);
}

[JsonConverter(typeof(PlayerOpConverter))]
public interface IPlayerOp
{
    bool IsConfirmed { get; set; }
    bool IsLocalOnly { get; set; }
    //META
    string OpId { get; set; }
    string SessionId { get; set; }
    long DSI { get; set; }
    string EntityId { get; set; }
    EntityType EntityType { get; }
    //DATA
    string OpType { get; } 
    string ChangeValue { get; set; }
    string ChangeKey { get; set; }
    int ChangeNumber { get; set; }
    //SERVER_MARKS
    long GSI { get; set; }
    Timestamp Timestamp { get; set; }
    //VERSION
    int Version { get; set; }
    Dictionary<string, object> ToFlushPayload(); 
    void SetupFromData(Dictionary<string, object> data);
}

public abstract class BasePlayerOp : IPlayerOp
{
    public bool IsConfirmed { get; set; }
    public bool IsLocalOnly { get; set; }
    // META
    public string OpId { get; set; } = Guid.NewGuid().ToString();
    public string SessionId { get; set; }
    public long DSI { get; set; }
    public abstract string EntityId { get; set; }
    public abstract EntityType EntityType { get; }

    // DATA
    public abstract string OpType { get; }
    public virtual string ChangeValue { get; set; }
    public virtual string ChangeKey { get; set; }
    public virtual int ChangeNumber { get; set; }

    // SERVER MARKS
    public long GSI { get; set; }
    public Timestamp Timestamp { get; set; }

    // VERSION
    public abstract int Version { get; set; }

    public BasePlayerOp()
    {
    }
    public BasePlayerOp(string entityId)
    {
        EntityId = entityId;
        Version = 1;
    }

    // FOR FLUSH
    public virtual Dictionary<string, object> ToFlushPayload()
    {
        return new Dictionary<string, object>
        {
            { "opId", OpId },
            { "entityId", EntityId },
            { "sessionId", SessionId },
            { "dsi", DSI },
            { "type", OpType },
            { "version", Version },
            { "data", new Dictionary<string, object> {
                { "v_str", ChangeValue },
                { "v_int", ChangeNumber },
                { "key", ChangeKey }
            }}
        };
    }

    public abstract void SetupFromData(Dictionary<string, object> data);
}