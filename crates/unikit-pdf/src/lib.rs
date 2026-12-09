//! PDF category. Tools are added here one at a time from approved specs.

pub mod impose;

use unikit_core::Registry;

/// Category id used by every PDF tool.
pub const CATEGORY_ID: &str = "pdf";

/// Register the PDF category (its tools are added as they are built).
pub fn register(registry: &mut Registry) {
    registry.add_category(CATEGORY_ID, "PDF");
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn registers_category() {
        let mut r = Registry::new();
        register(&mut r);
        assert_eq!(r.categories()[0].name, "PDF");
    }
}
