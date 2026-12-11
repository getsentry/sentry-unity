/*
 * Sentry Switch Stubs
 *
 * No-op stubs for the sentry-switch bindings. sentry-switch is distributed under NDA, so without
 * them the player fails to link for anyone who does not have it.
 *
 * `SwitchNativeStub` copies this file into the user's project while the real libraries are missing.
 * Edit the original here; a copy that differs from it is rewritten from this file.
 *
 * `sentry_init` returns failure so `SentryNativeSwitch` reports native support as unavailable
 * instead of silently reporting nothing. Managed Sentry features are unaffected.
 */

#include <stddef.h>
#include <stdint.h>
#include <stdarg.h>

/* sentry_value_t is an opaque 64-bit union in sentry-native */
typedef union {
    uint64_t _bits;
    double _double;
} sentry_value_t;

/* Null value constant */
static const sentry_value_t SENTRY_VALUE_NULL = {0};

/* sentry_uuid_t is a 16-byte struct in sentry-native */
typedef struct {
    char bytes[16];
} sentry_uuid_t;

/* Nil UUID, returned by sentry-native when an attachment is not added */
static const sentry_uuid_t SENTRY_UUID_NIL = {{0}};

/*
 * =============================================================================
 * sentry-native Core Functions
 * =============================================================================
 */

void* sentry_options_new(void)
{
    /* Return non-null to indicate "success" - value is opaque anyway */
    return (void*)1;
}

int sentry_init(void* options)
{
    /* Return -1 to indicate failure to let sentry-unity degrade gracefully */
    return -1;
}

int sentry_close(void)
{
    /* Success, matching sentry-native's `int sentry_close(void)` */
    return 0;
}

/*
 * =============================================================================
 * sentry_options_set_* Functions (No-op)
 * =============================================================================
 */

void sentry_options_set_dsn(void* options, const char* dsn)
{
    (void)options;
    (void)dsn;
}

void sentry_options_set_release(void* options, const char* release)
{
    (void)options;
    (void)release;
}

void sentry_options_set_environment(void* options, const char* environment)
{
    (void)options;
    (void)environment;
}

void sentry_options_set_debug(void* options, int debug)
{
    (void)options;
    (void)debug;
}

void sentry_options_set_sample_rate(void* options, double rate)
{
    (void)options;
    (void)rate;
}

void sentry_options_set_database_path(void* options, const char* path)
{
    (void)options;
    (void)path;
}

void sentry_options_set_auto_session_tracking(void* options, int track)
{
    (void)options;
    (void)track;
}

void sentry_options_set_attach_screenshot(void* options, int attach)
{
    (void)options;
    (void)attach;
}

void sentry_options_set_shutdown_timeout(void* options, uint64_t shutdown_timeout)
{
    (void)options;
    (void)shutdown_timeout;
}

void sentry_options_set_enable_app_hang_tracking(void* options, int enabled)
{
    (void)options;
    (void)enabled;
}

void sentry_options_set_app_hang_timeout(void* options, uint64_t timeout)
{
    (void)options;
    (void)timeout;
}

void sentry_options_set_app_hang_mode(void* options, int mode)
{
    (void)options;
    (void)mode;
}

void sentry_options_set_logger(void* options, void* logger, void* userdata)
{
    (void)options;
    (void)logger;
    (void)userdata;
}

void sentry_options_set_logger_enabled_when_crashed(void* options, int enabled)
{
    (void)options;
    (void)enabled;
}

/*
 * =============================================================================
 * sentry_value_* Functions
 * =============================================================================
 */

sentry_value_t sentry_value_new_null(void)
{
    return SENTRY_VALUE_NULL;
}

sentry_value_t sentry_value_new_bool(int value)
{
    (void)value;
    return SENTRY_VALUE_NULL;
}

sentry_value_t sentry_value_new_int32(int32_t value)
{
    (void)value;
    return SENTRY_VALUE_NULL;
}

sentry_value_t sentry_value_new_double(double value)
{
    (void)value;
    return SENTRY_VALUE_NULL;
}

sentry_value_t sentry_value_new_string(const char* value)
{
    (void)value;
    return SENTRY_VALUE_NULL;
}

sentry_value_t sentry_value_new_object(void)
{
    return SENTRY_VALUE_NULL;
}

sentry_value_t sentry_value_new_breadcrumb(const char* type, const char* message)
{
    (void)type;
    (void)message;
    return SENTRY_VALUE_NULL;
}

int sentry_value_set_by_key(sentry_value_t value, const char* k, sentry_value_t v)
{
    (void)value;
    (void)k;
    (void)v;
    return 0;
}

int sentry_value_is_null(sentry_value_t value)
{
    (void)value;
    /* Return 1 (true) - all stub values are effectively null */
    return 1;
}

int32_t sentry_value_as_int32(sentry_value_t value)
{
    (void)value;
    return 0;
}

double sentry_value_as_double(sentry_value_t value)
{
    (void)value;
    return 0.0;
}

const char* sentry_value_as_string(sentry_value_t value)
{
    (void)value;
    return NULL;
}

size_t sentry_value_get_length(sentry_value_t value)
{
    (void)value;
    return 0;
}

sentry_value_t sentry_value_get_by_index(sentry_value_t value, size_t index)
{
    (void)value;
    (void)index;
    return SENTRY_VALUE_NULL;
}

sentry_value_t sentry_value_get_by_key(sentry_value_t value, const char* key)
{
    (void)value;
    (void)key;
    return SENTRY_VALUE_NULL;
}

int sentry_value_decref(sentry_value_t value)
{
    /* Refcount reached zero, matching sentry-native's `int sentry_value_decref(sentry_value_t)` */
    (void)value;
    return 0;
}

/*
 * =============================================================================
 * Scope/Context Functions (No-op)
 * =============================================================================
 */

void sentry_set_context(const char* key, sentry_value_t value)
{
    (void)key;
    (void)value;
}

void sentry_add_breadcrumb(sentry_value_t breadcrumb)
{
    (void)breadcrumb;
}

void sentry_set_tag(const char* key, const char* value)
{
    (void)key;
    (void)value;
}

void sentry_remove_tag(const char* key)
{
    (void)key;
}

void sentry_set_user(sentry_value_t user)
{
    (void)user;
}

void sentry_remove_user(void)
{
    /* No-op */
}

void sentry_set_extra(const char* key, sentry_value_t value)
{
    (void)key;
    (void)value;
}

void sentry_remove_extra(const char* key)
{
    (void)key;
}

void sentry_set_trace(const char* trace_id, const char* parent_span_id)
{
    (void)trace_id;
    (void)parent_span_id;
}

void sentry_set_environment(const char* environment)
{
    (void)environment;
}

sentry_uuid_t sentry_attach_file(const char* path)
{
    (void)path;
    return SENTRY_UUID_NIL;
}

sentry_uuid_t sentry_attach_bytes(const char* buffer, size_t buffer_length, const char* filename)
{
    (void)buffer;
    (void)buffer_length;
    (void)filename;
    return SENTRY_UUID_NIL;
}

void sentry_clear_attachments(void)
{
    /* No-op */
}

/*
 * =============================================================================
 * Crash Detection Functions
 * =============================================================================
 */

int sentry_get_crashed_last_run(void)
{
    /* Return 0 - no crash detected (since we're not tracking) */
    return 0;
}

int sentry_reinstall_backend(void)
{
    /* Success, matching sentry-native's `int sentry_reinstall_backend(void)` */
    return 0;
}

void sentry_app_hang_heartbeat(void)
{
    /* No-op */
}

void sentry_app_hang_pause(void)
{
    /* No-op */
}

sentry_value_t sentry_get_modules_list(void)
{
    /* Return null - no modules to report */
    return SENTRY_VALUE_NULL;
}

/*
 * =============================================================================
 * Switch Helper Functions
 * =============================================================================
 */

int sentry_switch_utils_mount(void)
{
    /* Return 1 to indicate success - allows SDK initialization to proceed */
    return 1;
}

const char* sentry_switch_utils_get_cache_path(void)
{
    /* Return a valid-looking path */
    return "sentry:/";
}

int sentry_switch_utils_is_mounted(void)
{
    /* Return 1 - pretend we're mounted */
    return 1;
}

void sentry_switch_utils_unmount(void)
{
    /* No-op */
}

const char* sentry_switch_utils_get_default_user_id(void)
{
    /* Return empty string - no user ID available */
    return "";
}

int sentry_switch_utils_is_network_available(void)
{
    /* No native SDK to ask - assume usable and let the transport's backoff take over */
    return 1;
}

/*
 * =============================================================================
 * Utility Functions
 * =============================================================================
 */

int vsnprintf_sentry(char* buffer, size_t size, const char* format, va_list args)
{
    (void)format;
    (void)args;

    /* Just null-terminate the buffer and return 0 */
    if (buffer != NULL && size > 0)
    {
        buffer[0] = '\0';
    }
    return 0;
}
