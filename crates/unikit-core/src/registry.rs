//! How categories and tools describe themselves so the UI can list them.

use serde::{Deserialize, Serialize};

#[derive(Debug, Clone, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub struct CategoryId(pub String);

/// A group of related tools (PDF, Image, ...).
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct Category {
    pub id: CategoryId,
    pub name: String,
}

/// Static description of one tool, shown in menus and search.
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ToolInfo {
    pub id: String,
    pub name: String,
    pub category: CategoryId,
    pub summary: String,
}

/// Implemented by every tool. Real work (`plan` / `run`) is added tool by tool.
pub trait Tool: Send + Sync {
    fn info(&self) -> ToolInfo;
}

/// Categories and tools known to the application.
#[derive(Default)]
pub struct Registry {
    categories: Vec<Category>,
    tools: Vec<Box<dyn Tool>>,
}

impl Registry {
    pub fn new() -> Self {
        Self::default()
    }

    pub fn add_category(&mut self, id: &str, name: &str) -> CategoryId {
        let cid = CategoryId(id.to_string());
        if !self.categories.iter().any(|c| c.id == cid) {
            self.categories.push(Category {
                id: cid.clone(),
                name: name.to_string(),
            });
        }
        cid
    }

    pub fn add_tool(&mut self, tool: Box<dyn Tool>) {
        self.tools.push(tool);
    }

    pub fn categories(&self) -> &[Category] {
        &self.categories
    }

    pub fn tools(&self) -> Vec<ToolInfo> {
        self.tools.iter().map(|t| t.info()).collect()
    }

    pub fn tools_in(&self, category: &CategoryId) -> Vec<ToolInfo> {
        self.tools()
            .into_iter()
            .filter(|t| &t.category == category)
            .collect()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    struct Dummy(CategoryId);
    impl Tool for Dummy {
        fn info(&self) -> ToolInfo {
            ToolInfo {
                id: "dummy".into(),
                name: "Dummy".into(),
                category: self.0.clone(),
                summary: "test".into(),
            }
        }
    }

    #[test]
    fn groups_tools_by_category() {
        let mut r = Registry::new();
        let pdf = r.add_category("pdf", "PDF");
        let img = r.add_category("image", "Image");
        r.add_tool(Box::new(Dummy(pdf.clone())));
        assert_eq!(r.categories().len(), 2);
        assert_eq!(r.tools_in(&pdf).len(), 1);
        assert!(r.tools_in(&img).is_empty());
    }

    #[test]
    fn category_is_added_once() {
        let mut r = Registry::new();
        r.add_category("pdf", "PDF");
        r.add_category("pdf", "PDF");
        assert_eq!(r.categories().len(), 1);
    }
}
