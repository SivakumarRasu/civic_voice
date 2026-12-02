# Infrastructure and deployment

The production environment uses existing Azure Container Apps, an Azure Container Apps environment, and Azure Container Registry resources. The supported production entry point is [`deploy.sh`](../deploy.sh), which builds and deploys application images to those existing resources; it does not provision infrastructure.

This directory does not currently contain Bicep, Terraform, or other infrastructure-as-code definitions. Do not delete or recreate Azure resources as part of local development or repository cleanup. Keep credentials in Azure-managed secrets and authenticate with Azure CLI.

See the [Development Guide](../docs/DEVELOPMENT_GUIDE.md) for the supported deployment command and safety notes.
