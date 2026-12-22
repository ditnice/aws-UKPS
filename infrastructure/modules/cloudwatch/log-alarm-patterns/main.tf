locals {
  # The backend ECS container settings that the backend alarm patterns depend on: one JSON object
  # per log entry, stack trace included, so the error alarm can match on the level field. Scopes
  # add the request's TraceId, RequestId and RequestPath to each entry.
  backend_logging_environment = {
    Logging__Console__FormatterName                   = "json"
    Logging__Console__FormatterOptions__IncludeScopes = "true"
  }

  backend_log_pattern_alarms = {
    # With backend_logging_environment set, each log entry is one event with the stack trace
    # inside it, so this counts each Error or Critical entry once. Matching on text such as
    # "Exception" counted every stack trace line and fired on expected, handled failures.
    # HTTP 5XX responses are covered by the ecs-alerts target group alarm and the alb-alerts
    # load balancer alarm.
    error-logs = {
      pattern           = "{ $.LogLevel = \"Error\" || $.LogLevel = \"Critical\" }"
      alarm_description = "Backend ECS logs contain Error or Critical entries"
    }
    # An exception that escapes Program.cs (such as a failed migration at startup) is written by
    # the .NET runtime as plain text, not through the JSON logger, so the filter above misses it.
    unhandled-exception-logs = {
      pattern           = "\"Unhandled exception.\""
      alarm_description = "Backend crashed with an unhandled exception"
    }
  }

  frontend_log_pattern_alarms = {
    # The frontend logs plain Node console output with no level prefix, so this matches the
    # markers real failures leave: Next.js's uncaught error marker, Error objects printed by
    # console.error ("Error: msg", "TypeError: msg", or "[Error: msg]" with no stack; a stack's
    # "at ..." lines are separate events and do not match), and fatal Postgres errors (such as a
    # rejected password). A console.error of a value that is not an Error (such as
    # { error: response }) leaves no marker and is not caught. "ERROR" and "Exception" never
    # appear in these logs. HTTP 5XX responses are covered by the ecs-alerts target group alarm
    # and the alb-alerts load balancer alarm.
    #
    # When the frontend switches to the Pino logger for Next.js, its logs become JSON with a
    # numeric level, and this pattern should change to { $.level >= 50 } (Pino error = 50,
    # fatal = 60). A filter cannot mix JSON and text terms, so anything still written by plain
    # console calls (such as Next.js's own ⨯ errors) would need routing through Pino or its own
    # alarm.
    error-logs = {
      pattern           = "?\"⨯\" ?\"Error:\" ?\"severity: 'FATAL'\""
      alarm_description = "Frontend ECS logs contain uncaught errors or fatal database errors"
    }
  }
}
