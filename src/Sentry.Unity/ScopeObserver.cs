using System.Collections.Generic;
using System.Linq;
using Sentry.Extensibility;
using Sentry.Unity.Json;

namespace Sentry.Unity;

/// <summary>
/// Sentry Unity Scope Observer wrapper for the common behaviour across platforms.
/// </summary>
internal abstract class ScopeObserver : IScopeObserver
{
    private readonly SentryOptions _options;
    private readonly string _name;

    // What this initialization synced to the native SDK, so a native SDK that keeps running when the game initializes
    // again can drop it.
    private readonly object _syncedLock = new();
    private readonly HashSet<string> _syncedTags = new();
    private readonly HashSet<string> _syncedExtras = new();
    private bool _syncedUser;
    private bool _syncedAttachments;

    public ScopeObserver(
        string name, SentryOptions options)
    {
        _name = name;
        _options = options;
    }

    public void AddBreadcrumb(Breadcrumb breadcrumb)
    {
        _options.LogDebug("{0} Scope Sync - Adding breadcrumb m:\"{1}\" l:\"{2}\"", _name,
            breadcrumb.Message, breadcrumb.Level);
        AddBreadcrumbImpl(breadcrumb);
    }

    public abstract void AddBreadcrumbImpl(Breadcrumb breadcrumb);

    public void SetExtra(string key, object? value)
    {
        var serialized = value is null ? null : SafeSerializer.SerializeSafely(value);
        if (value is not null && serialized is null)
        {
            _options.LogWarning("{0} Scope Sync - SetExtra k:\"{1}\" v:\"{2}\" - value was serialized as null",
                _name, key, value);
        }
        else
        {
            _options.LogDebug("{0} Scope Sync - Setting Extra k:\"{1}\" v:\"{2}\"", _name, key, value);
        }
        lock (_syncedLock)
        {
            if (serialized is null)
            {
                _syncedExtras.Remove(key);
            }
            else
            {
                _syncedExtras.Add(key);
            }
        }
        SetExtraImpl(key, serialized);
    }

    public abstract void SetExtraImpl(string key, string? value);

    /// <summary>
    /// Removes an extra. Sets it to <c>null</c> unless the platform removes it another way.
    /// </summary>
    public virtual void UnsetExtraImpl(string key) => SetExtraImpl(key, null);

    public void SetTag(string key, string value)
    {
        _options.LogDebug("{0} Scope Sync - Setting Tag k:\"{1}\" v:\"{2}\"", _name, key, value);
        lock (_syncedLock)
        {
            _syncedTags.Add(key);
        }
        SetTagImpl(key, value);
    }

    public abstract void SetTagImpl(string key, string value);

    public void UnsetTag(string key)
    {
        _options.LogDebug("{0} Scope Sync - Unsetting Tag k:\"{1}\"", _name, key);
        lock (_syncedLock)
        {
            _syncedTags.Remove(key);
        }
        UnsetTagImpl(key);
    }

    public abstract void UnsetTagImpl(string key);

    public void SetUser(SentryUser? user)
    {
        if (user is null)
        {
            _options.LogDebug("{0} Scope Sync - Unsetting User", _name);
            lock (_syncedLock)
            {
                _syncedUser = false;
            }
            UnsetUserImpl();
        }
        else
        {
            _options.LogDebug("{0} Scope Sync - Setting User i:\"{1}\" n:\"{2}\"", _name, user.Id,
                user.Username);
            lock (_syncedLock)
            {
                _syncedUser = true;
            }
            SetUserImpl(user);
        }
    }

    public abstract void SetUserImpl(SentryUser user);

    public abstract void UnsetUserImpl();

    public void SetTrace(SentryId traceId, SpanId spanId)
    {
        _options.LogDebug("{0} Scope Sync - Setting Trace traceId:{1} spanId:{2}", _name, traceId, spanId);
        SetTraceImpl(traceId, spanId);
    }

    public abstract void SetTraceImpl(SentryId traceId, SpanId spanId);

    public void SetEnvironment(string? environment)
    {
        _options.LogDebug("{0} Scope Sync - Setting Environment e:\"{1}\"", _name, environment);
        SetEnvironmentImpl(environment);
    }

    public abstract void SetEnvironmentImpl(string? environment);

    public void AddAttachment(SentryAttachment attachment)
    {
        if (attachment.Content is FileAttachmentContent or ByteAttachmentContent)
        {
            lock (_syncedLock)
            {
                _syncedAttachments = true;
            }
        }

        if (attachment.Content is FileAttachmentContent fileContent)
        {
            _options.LogDebug("{0} Scope Sync - Adding file attachment \"{1}\"", _name, fileContent.FilePath);
            AddFileAttachmentImpl(fileContent.FilePath, attachment.FileName, attachment.ContentType);
        }
        else if (attachment.Content is ByteAttachmentContent byteContent)
        {
            _options.LogDebug("{0} Scope Sync - Adding byte attachment \"{1}\" ({2} bytes)", _name, attachment.FileName, byteContent.Bytes.Length);
            AddByteAttachmentImpl(byteContent.Bytes, attachment.FileName, attachment.ContentType);
        }
        else
        {
            _options.LogDebug("{0} Scope Sync - Skipping attachment \"{1}\" (unsupported content type for native sync)", _name, attachment.FileName);
        }
    }

    public abstract void AddFileAttachmentImpl(string filePath, string fileName, string? contentType);

    public abstract void AddByteAttachmentImpl(byte[] data, string fileName, string? contentType);

    public void ClearAttachments()
    {
        _options.LogDebug("{0} Scope Sync - Clearing attachments", _name);
        lock (_syncedLock)
        {
            _syncedAttachments = false;
        }
        ClearAttachmentsImpl();
    }

    public abstract void ClearAttachmentsImpl();

    /// <summary>
    /// Clears the native SDK's breadcrumbs. Does nothing unless the platform supports it.
    /// </summary>
    public virtual void ClearBreadcrumbsImpl() { }

    /// <summary>
    /// Drops the tags, extras, user and attachments this initialization synced to a native SDK that keeps running when
    /// the game initializes again, so the next initialization starts from a clean scope.
    /// </summary>
    /// <param name="clearBreadcrumbs">Whether the breadcrumbs go too: only when the game owns the native SDK's scope.</param>
    internal void Reset(bool clearBreadcrumbs)
    {
        _options.LogDebug("{0} Scope Sync - Undoing the previous initialization's scope", _name);

        string[] tags;
        string[] extras;
        bool user;
        bool attachments;
        lock (_syncedLock)
        {
            tags = _syncedTags.ToArray();
            extras = _syncedExtras.ToArray();
            user = _syncedUser;
            attachments = _syncedAttachments;
            _syncedTags.Clear();
            _syncedExtras.Clear();
            _syncedUser = false;
            _syncedAttachments = false;
        }

        foreach (var tag in tags)
        {
            UnsetTagImpl(tag);
        }

        foreach (var extra in extras)
        {
            UnsetExtraImpl(extra);
        }

        if (user)
        {
            UnsetUserImpl();
        }

        if (attachments)
        {
            ClearAttachmentsImpl();
        }

        if (clearBreadcrumbs)
        {
            ClearBreadcrumbsImpl();
        }
    }
}
