mock_provider "azurerm" {}
mock_provider "random" {}

run "exported_project" {
  command = plan

  variables {
    sa_password = "mock-plan-only"
  }

  assert {
    condition = (
      output.database_provider == "postgres" &&
      output.database_name == "inventory" &&
      azurerm_container_group.database_container_group.container[0].image == "registry.example.org/inventory:1.0" &&
      one(azurerm_container_group.database_container_group.exposed_port).port == 5432
    )
    error_message = "The standalone project must load the exported provider, database name and image automatically."
  }
}
