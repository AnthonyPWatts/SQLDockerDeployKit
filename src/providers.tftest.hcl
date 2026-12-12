mock_provider "azurerm" {}
mock_provider "random" {}

variables {
  sa_password = "mock-plan-only"
}

run "sqlserver_default" {
  command = plan

  assert {
    condition = (
      output.database_provider == "sqlserver" &&
      azurerm_container_group.database_container_group.container[0].image == "ghcr.io/anthonypwatts/sqlparcel/database-container:main" &&
      one(azurerm_container_group.database_container_group.exposed_port).port == 1433 &&
      azurerm_container_group.database_container_group.container[0].secure_environment_variables["MSSQL_SA_PASSWORD"] == var.sa_password
    )
    error_message = "The default deployment must preserve the SQL Server image, port and secure password."
  }
}

run "postgres_default" {
  command = plan

  variables {
    database_provider = "postgres"
  }

  assert {
    condition = (
      azurerm_container_group.database_container_group.container[0].image == "ghcr.io/anthonypwatts/sqlparcel/database-container-postgres:main" &&
      one(azurerm_container_group.database_container_group.exposed_port).port == 5432 &&
      azurerm_container_group.database_container_group.container[0].secure_environment_variables["POSTGRES_PASSWORD"] == var.sa_password
    )
    error_message = "PostgreSQL must retain its image, port and secure password."
  }
}

run "legacy_sqlserver" {
  command = plan

  variables {
    image_namespace = "sqldockerdeploykit"
  }

  assert {
    condition     = azurerm_container_group.database_container_group.container[0].image == "ghcr.io/anthonypwatts/sqldockerdeploykit/database-container:main"
    error_message = "The original SQL Server image must remain selectable."
  }
}

run "legacy_postgres" {
  command = plan

  variables {
    database_provider = "postgres"
    image_namespace   = "sqldockerdeploykit"
  }

  assert {
    condition     = azurerm_container_group.database_container_group.container[0].image == "ghcr.io/anthonypwatts/sqldockerdeploykit/database-container-postgres:main"
    error_message = "The original PostgreSQL image must remain selectable."
  }
}

run "custom_postgres" {
  command = plan

  variables {
    database_provider = "postgres"
    database_image    = "example.org/team/stock:1.2.3"
    database_name     = "inventory"
  }

  assert {
    condition = (
      azurerm_container_group.database_container_group.container[0].image == var.database_image &&
      azurerm_container_group.database_container_group.container[0].secure_environment_variables["POSTGRES_PASSWORD"] == var.sa_password &&
      one(azurerm_container_group.database_container_group.exposed_port).port == 5432 &&
      output.database_name == "inventory"
    )
    error_message = "The custom image must preserve PostgreSQL bindings and connection information."
  }
}

run "custom_sqlserver_digest" {
  command = plan

  variables {
    database_image = "example.org/team/stock@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
  }

  assert {
    condition = (
      azurerm_container_group.database_container_group.container[0].image == var.database_image &&
      output.database_name == null
    )
    error_message = "Preserve the digest and avoid advertising MoviesDB for an arbitrary image."
  }
}

run "untagged_image" {
  command = plan

  variables {
    database_image = "example.org/team/stock"
  }

  expect_failures = [var.database_image]
}
