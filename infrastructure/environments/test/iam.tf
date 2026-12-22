data "aws_iam_policy_document" "backend_cognito_secret" {
  statement {
    sid       = "ReadCognitoClientSecret"
    effect    = "Allow"
    actions   = ["secretsmanager:GetSecretValue"]
    resources = [module.cognito.client_secret_arn]
  }

  statement {
    sid       = "DecryptCognitoClientSecret"
    effect    = "Allow"
    actions   = ["kms:Decrypt"]
    resources = [module.kms_backend.app_key_arn]

    condition {
      test     = "StringEquals"
      variable = "kms:ViaService"
      values   = ["secretsmanager.${var.region}.amazonaws.com"]
    }
  }
}

data "aws_iam_policy_document" "backend_cognito" {
  # The app signs in to the database as its own user with IAM authentication: it has no
  # password and cannot read the master user's secret. The user is created by a migration.
  statement {
    sid       = "ConnectToAuroraAsAppUser"
    effect    = "Allow"
    actions   = ["rds-db:connect"]
    resources = ["${module.aurora_backend.iam_db_user_arn_prefix}/${local.backend_db_app_user}"]
  }

  statement {
    sid    = "ManageUkpsCognitoUsers"
    effect = "Allow"
    actions = [
      "cognito-idp:AdminCreateUser",
      "cognito-idp:AdminDeleteUser",
      "cognito-idp:AdminInitiateAuth",
      "cognito-idp:AdminRespondToAuthChallenge",
      "cognito-idp:AdminGetUser",
      "cognito-idp:AdminGetUserAuthFactors",
      "cognito-idp:AdminSetUserPassword",
      "cognito-idp:AdminSetUserMFAPreference",
      "cognito-idp:AdminUpdateUserAttributes",
      "cognito-idp:AdminDeleteSoftwareToken",
      "cognito-idp:AdminDeleteUserAttributes",
      "cognito-idp:AdminUserGlobalSignOut",
    ]
    resources = [module.cognito.user_pool_arn]
  }

  statement {
    sid     = "SendApplicationEmail"
    effect  = "Allow"
    actions = ["ses:SendEmail"]
    resources = [
      module.ses.identity_arn,
      module.ses.configuration_set_arn,
    ]

    condition {
      test     = "StringEquals"
      variable = "ses:FromAddress"
      values   = [module.ses.from_email_address]
    }
  }

  statement {
    sid    = "SendEmailToQueue"
    effect = "Allow"
    actions = [
      "sqs:SendMessage",
      "sqs:GetQueueAttributes",
      "sqs:ReceiveMessage",
      "sqs:DeleteMessage",
    ]
    resources = [module.sqs_email_backend.queue_arn]
  }
}


data "aws_iam_policy_document" "frontend_secrets" {
  statement {
    sid    = "ReadFrontendSecrets"
    effect = "Allow"
    actions = [
      "secretsmanager:GetSecretValue",
    ]
    resources = [
      aws_secretsmanager_secret.frontend_payload_secret.arn,
      module.aurora_frontend.master_user_secret_arn,
    ]
  }

  statement {
    sid       = "DecryptFrontendPayloadSecret"
    effect    = "Allow"
    actions   = ["kms:Decrypt"]
    resources = [module.kms_frontend.app_key_arn]

    condition {
      test     = "StringEquals"
      variable = "kms:ViaService"
      values   = ["secretsmanager.${var.region}.amazonaws.com"]
    }
  }
}

# The app reads the database password itself, so it picks up RDS password rotation.
data "aws_iam_policy_document" "frontend_task" {
  statement {
    sid       = "ReadAuroraMasterPassword"
    effect    = "Allow"
    actions   = ["secretsmanager:GetSecretValue"]
    resources = [module.aurora_frontend.master_user_secret_arn]
  }
}
