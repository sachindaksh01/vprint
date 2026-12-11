//! Vprint **Curves** — analyses a customer PDF, converts its fonts to curves, flattens only the
//! objects an output cannot carry, and exports CDR (through CorelDRAW itself), PDF, EPS, SVG
//! and PNG, with a visual comparison against the original. The customer's file is never
//! written to: every step reads a copy in a work folder.

pub mod analysis;
pub mod compare;
pub mod content;
pub mod engine;
pub mod export;
pub mod flatten;
pub mod fonts;
pub mod gs;
pub mod images;
pub mod interp;
pub mod outline;
pub mod pdf;
pub mod process;
pub mod render;
pub mod type1;
pub mod zip;

pub use lopdf;

#[derive(Debug, thiserror::Error)]
pub enum Error {
    #[error(
        "This PDF is protected with an open password. Open it in Acrobat with the password and save an unprotected copy, then try again."
    )]
    Password,
    #[error("The PDF could not be read: {0}")]
    Unreadable(String),
    #[error("{0}")]
    Denied(String),
    #[error(
        "Ghostscript was not found. Install GPL Ghostscript 10 (ghostscript.com) or set its path in Curves settings. ({0})"
    )]
    NoGhostscript(String),
    #[error("Ghostscript failed: {0}")]
    Gs(String),
    #[error("Cancelled")]
    Cancelled,
    #[error("{0}")]
    Msg(String),
    #[error("could not read or write a file: {0}")]
    Io(#[from] std::io::Error),
    #[error("PDF error: {0}")]
    Pdf(#[from] lopdf::Error),
}

pub type Result<T> = std::result::Result<T, Error>;
