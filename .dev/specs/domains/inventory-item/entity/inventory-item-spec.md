# InventoryItem Aggregate Spec

## Aggregate
- Name: `InventoryItem`
- Bounded Context: `Inventory`
- Domain Namespace: `InventoryControl.Domains`

## Description

`InventoryItem` tracks available stock for a product in the Inventory bounded context.

## Attributes

- `Id: Guid`
- `ProductId: Guid`
- `Stock: int`

## Behaviors

- Initialize stock
- Increase stock
- Decrease stock
- Restock returned quantity

## Business Rules

- Decrease operations must fail when requested quantity exceeds available stock.
- Negative decrease quantity is invalid.
- Target-quality reconstruction requires initial stock to be non-negative and every increase, decrease, restock, or reservation quantity to be positive.
- A successful operation must never leave stock negative.
- Each ProductId owns at most one InventoryItem.

## Domain Events

Each stock adjustment receives an occurrence time from its application operation. The stock event and its corresponding integration event retain the same UTC instant.

- `StockIncreased`
- `StockDecreased`
- `StockReturned`

## Notes

- The aggregate returns domain result objects for stock operations instead of using exceptions for expected business failures such as insufficient stock.
- Current source does not fully enforce positive quantities for initialize/increase/restock; the reconstruction requirement intentionally strengthens this invariant.
