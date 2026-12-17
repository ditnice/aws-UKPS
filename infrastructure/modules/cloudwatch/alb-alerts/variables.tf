variable "project" {
  description = "Name of the project"
  type        = string

  validation {
    condition     = can(regex("^[a-z][a-z0-9-]{1,21}[a-z0-9]$", var.project))
    error_message = "Project must be 3-23 characters, start with a lowercase letter, end with a lowercase letter or number, and contain only lowercase letters, numbers, or hyphens."
  }
}

variable "environment" {
  description = "The environment to deploy to (e.g. dev, test, staging, etc.)"
  type        = string

  validation {
    condition     = contains(["dev", "test", "staging", "prod"], var.environment)
    error_message = "Environment must be one of: dev, test, staging, prod."
  }
}

variable "load_balancer_id" {
  description = "Application Load Balancer ARN suffix used for CloudWatch alarm dimensions"
  type        = string

  validation {
    condition     = can(regex("^app/[^/]+/[a-f0-9]+$", var.load_balancer_id))
    error_message = "Load balancer ID must be the ALB ARN suffix in the form app/<name>/<id>, not the full ARN."
  }
}

variable "sns_topic_arn" {
  description = "SNS topic ARN used for CloudWatch alarm notifications"
  type        = string

  validation {
    condition     = can(regex("^arn:aws(-[a-z]+)?:sns:[a-z0-9-]+:[0-9]{12}:[a-zA-Z0-9-_]+$", var.sns_topic_arn))
    error_message = "SNS topic ARN must be a valid SNS topic ARN."
  }
}

variable "elb_5xx_threshold" {
  description = "Number of HTTP 5XX responses returned by the load balancer itself in a period above which the alarm triggers"
  type        = number
  default     = 5

  validation {
    condition     = var.elb_5xx_threshold >= 0
    error_message = "ELB 5XX threshold must be 0 or greater."
  }
}

variable "evaluation_periods" {
  description = "Number of consecutive periods required before entering alarm state"
  type        = number
  default     = 1

  validation {
    condition     = var.evaluation_periods > 0
    error_message = "Evaluation periods must be greater than zero."
  }
}

variable "datapoints_to_alarm" {
  description = "Number of datapoints within evaluation_periods that must breach to alarm (null = all)"
  type        = number
  default     = null

  validation {
    condition     = var.datapoints_to_alarm == null || (var.datapoints_to_alarm > 0 && var.datapoints_to_alarm <= var.evaluation_periods)
    error_message = "datapoints_to_alarm must be null or a positive number no greater than evaluation_periods."
  }
}

variable "monitoring_period" {
  description = "CloudWatch metric collection period in seconds"
  type        = number
  default     = 60

  validation {
    condition = contains(
      [60, 120, 180, 240, 300, 600, 900, 1800, 3600],
      var.monitoring_period
    )

    error_message = "Monitoring period must be a supported value."
  }
}

variable "tags" {
  description = "Additional tags applied to all alarms"
  type        = map(string)
  default     = {}
}
