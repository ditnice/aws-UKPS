#!/bin/sh
# Floci runs this LocalStack-style ready hook once it is listening. It creates the AWS resources the
# backend uses in the Docker Compose stack; see the floci service in docker-compose.yml.
set -eu

aws --endpoint-url http://localhost:4566 sqs create-queue --queue-name ukps-e2e-email
# The floci: tags pin the pool ID, client ID and client secret so they match Cognito__UserPoolId,
# Cognito__ClientId, Cognito__ClientSecret and COGNITO_ISSUER.
# MFA and client settings mirror infrastructure/modules/cognito/main.tf.
aws --endpoint-url http://localhost:4566 cognito-idp create-user-pool \
  --pool-name ukps-e2e \
  --auto-verified-attributes email phone_number \
  --policies 'PasswordPolicy={MinimumLength=8,RequireUppercase=false,RequireLowercase=false,RequireNumbers=false,RequireSymbols=false}' \
  --account-recovery-setting 'RecoveryMechanisms=[{Name=verified_email,Priority=1}]' \
  --user-pool-tags 'floci:override-id=eu-west-2_e2e,floci:override-cognito-client-id=use-name,floci:override-cognito-client-secret=e2e_client_secret_not_a_secret'
aws --endpoint-url http://localhost:4566 cognito-idp set-user-pool-mfa-config \
  --user-pool-id eu-west-2_e2e \
  --mfa-configuration ON \
  --software-token-mfa-configuration Enabled=true \
  --sms-mfa-configuration '{"SmsAuthenticationMessage":"Your security code is {####}.","SmsConfiguration":{"SnsCallerArn":"arn:aws:iam::000000000000:role/e2e-sms","ExternalId":"e2e"}}'
# Created last, as the healthcheck waits for it.
aws --endpoint-url http://localhost:4566 cognito-idp create-user-pool-client \
  --user-pool-id eu-west-2_e2e \
  --client-name e2e \
  --generate-secret \
  --explicit-auth-flows ALLOW_ADMIN_USER_PASSWORD_AUTH \
  --auth-session-validity 15 \
  --access-token-validity 15 --id-token-validity 15 --refresh-token-validity 8 \
  --token-validity-units AccessToken=minutes,IdToken=minutes,RefreshToken=hours \
  --refresh-token-rotation Feature=ENABLED,RetryGracePeriodSeconds=10 \
  --enable-token-revocation
