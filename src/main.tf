provider "azurerm" {
  features {}
}

variable "sa_password" {
  description = "Database administrator password. SQL Server uses this for the sa account; PostgreSQL uses this for the postgres account."
  type        = string
  sensitive   = true
}

variable "database_image" {
  description = "Trusted public image with a tag or digest. Leave empty to deploy the bundled example."
  type        = string
  default     = ""
  nullable    = false

  validation {
    condition     = var.database_image == "" || can(regex("^([a-z0-9][a-z0-9.-]*(:[0-9]+)?/)?([a-z0-9][a-z0-9._-]*/)*[a-z0-9][a-z0-9._-]*(:[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}|@sha256:[a-f0-9]{64})$", var.database_image))
    error_message = "Supply an image with a tag or SHA-256 digest and no URL scheme or credentials."
  }
}

variable "database_name" {
  description = "Database already created by a custom image, for connection information only."
  type        = string
  default     = null
}

variable "image_namespace" {
  description = "GHCR namespace. Select sqldockerdeploykit to keep the original image reference."
  type        = string
  default     = "sqlparcel"

  validation {
    condition     = contains(["sqldockerdeploykit", "sqlparcel"], var.image_namespace)
    error_message = "image_namespace must be either sqldockerdeploykit or sqlparcel."
  }
}

variable "database_provider" {
  description = "Database provider to deploy. Supported values are sqlserver and postgres."
  type        = string
  default     = "sqlserver"

  validation {
    condition     = contains(["sqlserver", "postgres"], lower(var.database_provider))
    error_message = "database_provider must be either sqlserver or postgres."
  }
}

locals {
  provider_key = lower(var.database_provider)
  provider_settings = {
    sqlserver = {
      image                         = "ghcr.io/anthonypwatts/${var.image_namespace}/database-container:main"
      port                          = 1433
      password_environment_variable = "MSSQL_SA_PASSWORD"
      username                      = "sa"
      database_name                 = "MoviesDB"
    }
    postgres = {
      image                         = "ghcr.io/anthonypwatts/${var.image_namespace}/database-container-postgres:main"
      port                          = 5432
      password_environment_variable = "POSTGRES_PASSWORD"
      username                      = "postgres"
      database_name                 = "moviesdb"
    }
  }
  selected_provider = local.provider_settings[local.provider_key]
}

resource "azurerm_resource_group" "database_rg" {
  name     = "database-resource-group"
  location = "UK South"
}

resource "azurerm_container_group" "database_container_group" {
  name                = "databasecontainergroup"
  location            = azurerm_resource_group.database_rg.location
  resource_group_name = azurerm_resource_group.database_rg.name
  os_type             = "Linux"
  restart_policy      = "OnFailure"

  container {
    name   = "databasecontainer"
    image  = var.database_image == "" ? local.selected_provider.image : var.database_image
    cpu    = 0.5
    memory = 2.0

    secure_environment_variables = {
      (local.selected_provider.password_environment_variable) = var.sa_password
    }

    ports {
      port     = local.selected_provider.port
      protocol = "TCP"
    }
  }

  ip_address_type = "Public"
  dns_name_label  = "databasecontainergroup-${random_id.dns_suffix.hex}"
  exposed_port {
    port     = local.selected_provider.port
    protocol = "TCP"
  }
}

resource "random_id" "dns_suffix" {
  byte_length = 4
}

output "container_group_fqdn" {
  description = "Public DNS name assigned to the Azure Container Instance."
  value       = azurerm_container_group.database_container_group.fqdn
}

output "database_provider" {
  description = "Selected database provider."
  value       = local.provider_key
}

output "database_endpoint" {
  description = "Host and port clients can use to connect to the selected database provider."
  value       = "${azurerm_container_group.database_container_group.fqdn}:${local.selected_provider.port}"
}

output "database_name" {
  description = "Name of the database when known."
  value       = var.database_image == "" ? local.selected_provider.database_name : var.database_name
}

output "database_username" {
  description = "Administrator username for the selected provider image."
  value       = local.selected_provider.username
}
