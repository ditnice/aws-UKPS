output "backend_logging_environment" {
  description = "Backend ECS container environment variables that make it log one JSON object per entry, which backend_log_pattern_alarms relies on"
  value       = local.backend_logging_environment
}

output "backend_log_pattern_alarms" {
  description = "Log pattern alarms for the backend, for the ecs-alerts module's log_pattern_alarms input"
  value       = local.backend_log_pattern_alarms
}

output "frontend_log_pattern_alarms" {
  description = "Log pattern alarms for the frontend, for the ecs-alerts module's log_pattern_alarms input"
  value       = local.frontend_log_pattern_alarms
}
