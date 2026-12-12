mock_provider "azurerm" {}
mock_provider "random" {}

variables {
  sa_password = "mock-plan-only"
}

run "legacy_sqlserver_default" {
  command = plan

  assert {
    condition = (
      output.database_provider == "sqlserver" &&
      local.selected_provider.image == "ghcr.io/anthonypwatts/sqldockerdeploykit/database-container:main" &&
      one(azurerm_container_group.database_container_group.exposed_port).port == 1433 &&
      azurerm_container_group.database_container_group.container[0].secure_environment_variables["MSSQL_SA_PASSWORD"] == var.sa_password
    )
    error_message = "The default deployment must preserve the SQL Server image, port and secure password."
  }
}

run "legacy_postgres" {
  command = plan

  variables {
    database_provider = "postgres"
  }

  assert {
    condition = (
      local.selected_provider.image == "ghcr.io/anthonypwatts/sqldockerdeploykit/database-container-postgres:main" &&
      one(azurerm_container_group.database_container_group.exposed_port).port == 5432 &&
      azurerm_container_group.database_container_group.container[0].secure_environment_variables["POSTGRES_PASSWORD"] == var.sa_password
    )
    error_message = "PostgreSQL must retain its image, port and secure password."
  }
}

run "sqlparcel_alias" {
  command = plan

  variables {
    image_namespace = "sqlparcel"
  }

  assert {
    condition     = azurerm_container_group.database_container_group.container[0].image == "ghcr.io/anthonypwatts/sqlparcel/database-container:main"
    error_message = "The opt-in namespace must select the SQLParcel image."
  }
}
