output "elb_5xx_alarm_arn" {
  description = "ARN of the alarm on HTTP 5XX responses returned by the load balancer itself"
  value       = aws_cloudwatch_metric_alarm.elb_5xx.arn
}

output "alarm_arns" {
  description = "Map of ALB CloudWatch alarm ARNs keyed by alarm purpose"
  value = {
    elb_5xx = aws_cloudwatch_metric_alarm.elb_5xx.arn
  }
}
