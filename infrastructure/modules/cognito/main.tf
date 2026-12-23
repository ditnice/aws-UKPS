data "aws_caller_identity" "current" {}
data "aws_partition" "current" {}
data "aws_region" "current" {}

locals {
  name_prefix = "${var.project}-${var.environment}-${var.service_name}"
}

resource "aws_iam_role" "cognito_sms" {
  name = "${local.name_prefix}-cognito-sms"

  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Effect = "Allow"
        Principal = {
          Service = "cognito-idp.amazonaws.com"
        }
        Action = "sts:AssumeRole"
        Condition = {
          StringEquals = {
            "sts:ExternalId"    = local.name_prefix
            "aws:SourceAccount" = data.aws_caller_identity.current.account_id
          }
        }
      }
    ]
  })

  tags = merge(var.tags, {
    Name        = "${local.name_prefix}-cognito-sms"
    Environment = var.environment
    Project     = var.project
    Service     = var.service_name
  })
}

resource "aws_iam_role_policy" "cognito_sms" {
  name = "${local.name_prefix}-cognito-sms"
  role = aws_iam_role.cognito_sms.id

  # checkov:skip=CKV_AWS_355:SNS SMS publishing requires Resource "*" because there is no topic ARN.
  # checkov:skip=CKV_AWS_290:SNS SMS publishing requires Resource "*" because there is no topic ARN.
  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Effect   = "Allow"
        Action   = "sns:Publish"
        Resource = "*"
      }
    ]
  })
}

resource "aws_cognito_user_pool" "users" {
  name                = "${local.name_prefix}-users"
  deletion_protection = "ACTIVE"
  user_pool_tier      = "PLUS"

  alias_attributes         = ["email"]
  auto_verified_attributes = ["email", "phone_number"]

  schema {
    name                = "email"
    attribute_data_type = "String"
    required            = true
    mutable             = true

    string_attribute_constraints {
      min_length = 5
      max_length = 2048
    }
  }

  # Placeholder so backend client write_attributes can't modify other real attributes. Custom attributes can't be removed.
  schema {
    name                     = "no_client_write"
    attribute_data_type      = "String"
    mutable                  = true
    developer_only_attribute = false
    required                 = false

    # Avoids perpetual diff on custom string attributes
    string_attribute_constraints {
      min_length = 0
      max_length = 1
    }
  }

  username_configuration {
    case_sensitive = false
  }

  sign_in_policy {
    allowed_first_auth_factors = ["PASSWORD"]
  }

  admin_create_user_config {
    allow_admin_create_user_only = true
  }

  account_recovery_setting {
    recovery_mechanism {
      name     = "verified_email"
      priority = 1
    }
  }

  password_policy {
    minimum_length                   = 8
    password_history_size            = 1
    require_lowercase                = false
    require_numbers                  = false
    require_symbols                  = false
    require_uppercase                = false
    temporary_password_validity_days = 1
  }

  mfa_configuration = "ON"

  software_token_mfa_configuration {
    enabled = true
  }

  sms_configuration {
    external_id    = local.name_prefix
    sns_caller_arn = aws_iam_role.cognito_sms.arn
    sns_region     = data.aws_region.current.region
  }

  sms_authentication_message = "Your security code is {####}."

  user_attribute_update_settings {
    attributes_require_verification_before_update = ["email", "phone_number"]
  }

  user_pool_add_ons {
    advanced_security_mode = "AUDIT"
  }

  email_configuration {
    configuration_set      = var.ses_configuration_set_name
    email_sending_account  = "DEVELOPER"
    from_email_address     = var.email_from_address
    reply_to_email_address = var.email_reply_to_address
    source_arn             = var.ses_identity_arn
  }

  tags = merge(var.tags, {
    Name        = "${local.name_prefix}-users"
    Environment = var.environment
    Project     = var.project
    Service     = var.service_name
  })

  depends_on = [aws_iam_role_policy.cognito_sms]
  lifecycle {
    prevent_destroy = true

    precondition {
      condition     = startswith(var.ses_identity_arn, "arn:${data.aws_partition.current.partition}:ses:${data.aws_region.current.region}:${data.aws_caller_identity.current.account_id}:identity/")
      error_message = "SES identity ARN must belong to the current AWS account, partition, and provider region."
    }
  }
}

# Adds the sid claim to tokens. Uses awscc because the aws provider does not support it yet.
resource "awscc_cognito_user_pool_session_configuration_attachment" "users" {
  user_pool_id          = aws_cognito_user_pool.users.id
  user_session_tracking = "ENABLED"

  token_session = {
    max_per_user = 20
  }
}

resource "aws_cognito_user_pool_client" "backend" {
  name         = "${local.name_prefix}-backend"
  user_pool_id = aws_cognito_user_pool.users.id

  generate_secret                               = true
  enable_token_revocation                       = true
  enable_propagate_additional_user_context_data = true
  prevent_user_existence_errors                 = "ENABLED"
  explicit_auth_flows                           = ["ALLOW_ADMIN_USER_PASSWORD_AUTH"]
  # TODO: remove "email" from write_attributes at a later date.
  # It is only here because Cognito rejects app clients that cannot write the pool's required attributes,
  # and email is required. Users' access tokens can therefore change email without step-up (verification
  # of the new address is still enforced). Removing it needs a pool where email is not required, which
  # means recreating the pool.
  write_attributes = ["email", "custom:no_client_write"]

  access_token_validity  = 15
  id_token_validity      = 15
  refresh_token_validity = 8
  auth_session_validity  = 15

  token_validity_units {
    access_token  = "minutes"
    id_token      = "minutes"
    refresh_token = "hours"
  }

  refresh_token_rotation {
    feature                    = "ENABLED"
    retry_grace_period_seconds = 10
  }
}

resource "aws_secretsmanager_secret" "client" {
  # checkov:skip=CKV2_AWS_57: Cognito app client secrets cannot rotate in place; rotation requires coordinated client replacement.
  name                    = "${var.project}/${var.environment}/${var.service_name}/cognito-client"
  description             = "Confidential Cognito app client secret for ${local.name_prefix}"
  kms_key_id              = var.kms_key_arn
  recovery_window_in_days = 30

  tags = merge(var.tags, {
    Name        = "${local.name_prefix}-cognito-client"
    Environment = var.environment
    Project     = var.project
    Service     = var.service_name
  })

  lifecycle {
    prevent_destroy = true
  }
}

resource "aws_secretsmanager_secret_version" "client" {
  secret_id = aws_secretsmanager_secret.client.id
  secret_string_wo = jsonencode({
    ClientSecret = aws_cognito_user_pool_client.backend.client_secret
  })
  # The schema marker and app client ID create a new version when either the
  # payload shape or generated client secret changes.
  secret_string_wo_version = parseint(substr(md5("v2:${aws_cognito_user_pool_client.backend.id}"), 0, 8), 16)
}
