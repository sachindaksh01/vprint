//! UniKit core: the small, UI-free foundation every tool category builds on.
//!
//! * [`Unit`] / [`Length`] — one place for mm / cm / inch / point conversion.
//! * [`ToolInfo`], [`Tool`], [`Category`] — how tools describe themselves.
//! * [`Registry`] — the list the UI reads to build its menu.

pub mod registry;
pub mod units;

pub use registry::{Category, CategoryId, Registry, Tool, ToolInfo};
pub use units::{Length, Unit, UnitError};
