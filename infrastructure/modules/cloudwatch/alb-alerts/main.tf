# HTTPCode_ELB_5XX_Count counts errors the load balancer returns itself rather than a target:
# 502 when a task closes the connection or crashes mid-request, 503 when a target group has no
# healthy targets, and 504 when a target does not respond in time. The ecs-alerts module's
# HTTPCode_Target_5XX_Count alarm does not see these. The metric has no TargetGroup dimension,
# so one alarm covers every service behind the load balancer.
resource "aws_cloudwatch_metric_alarm" "elb_5xx" {
  alarm_name          = "${var.project}-${var.environment}-alb-elb-5xx-errors"
  comparison_operator = "GreaterThanThreshold"
  evaluation_periods  = var.evaluation_periods
  metric_name         = "HTTPCode_ELB_5XX_Count"
  namespace           = "AWS/ApplicationELB"
  period              = var.monitoring_period
  statistic           = "Sum"
  threshold           = var.elb_5xx_threshold
  treat_missing_data  = "notBreaching"
  datapoints_to_alarm = var.datapoints_to_alarm

  alarm_description = "The load balancer returned more than ${var.elb_5xx_threshold} HTTP 5XX responses of its own (502, 503 or 504) in a period."

  alarm_actions = [var.sns_topic_arn]
  ok_actions    = [var.sns_topic_arn]

  dimensions = {
    LoadBalancer = var.load_balancer_id
  }

  tags = merge(var.tags, {
    Name        = "${var.project}-${var.environment}-alb-elb-5xx-errors"
    Environment = var.environment
    Project     = var.project
  })
}
