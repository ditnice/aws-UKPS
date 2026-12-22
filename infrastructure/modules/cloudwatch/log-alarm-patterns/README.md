# log-alarm-patterns

The CloudWatch Logs alarm patterns for each service, and the backend logging settings they depend
on, kept in one place so every environment uses the same ones. It creates no resources: pass its
outputs to the ecs-alerts module and to the backend ECS container environment.

<!-- BEGIN_TF_DOCS -->
## Requirements

| Name | Version |
| ---- | ------- |
| <a name="requirement_terraform"></a> [terraform](#requirement\_terraform) | >= 1.10, < 2.0 |

## Providers

No providers.

## Modules

No modules.

## Resources

No resources.

## Inputs

No inputs.

## Outputs

| Name | Description |
| ---- | ----------- |
| <a name="output_backend_log_pattern_alarms"></a> [backend\_log\_pattern\_alarms](#output\_backend\_log\_pattern\_alarms) | Log pattern alarms for the backend, for the ecs-alerts module's log\_pattern\_alarms input |
| <a name="output_backend_logging_environment"></a> [backend\_logging\_environment](#output\_backend\_logging\_environment) | Backend ECS container environment variables that make it log one JSON object per entry, which backend\_log\_pattern\_alarms relies on |
| <a name="output_frontend_log_pattern_alarms"></a> [frontend\_log\_pattern\_alarms](#output\_frontend\_log\_pattern\_alarms) | Log pattern alarms for the frontend, for the ecs-alerts module's log\_pattern\_alarms input |
<!-- END_TF_DOCS -->
