//! The library of teaching materials: reads the files of a folder, keeps their analysis and the user's edits, and searches them.

pub mod extract;
pub mod lesson;
pub mod model;
pub mod relations;
pub mod review;
pub mod scan;
pub mod search;
pub mod store;

pub use model::*;
