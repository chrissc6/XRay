# Contributing to XRay

Thank you for your interest in contributing to XRay! 🎉

## How to Contribute

### Reporting Bugs

1. Check existing [issues](https://github.com/chrissc6/XRay/issues) to avoid duplicates
2. Open a new issue with:
   - Clear title and description
   - Steps to reproduce
   - Expected vs actual behavior
   - .NET version and OS

### Suggesting Features

Open an issue with the `enhancement` label describing:
- The problem you're trying to solve
- Your proposed solution
- Any alternatives you've considered

### Pull Requests

1. Fork the repository
2. Create a feature branch: `git checkout -b feature/my-feature`
3. Make your changes
4. Add/update tests as needed
5. Ensure all tests pass: `dotnet test`
6. Commit with a clear message
7. Push and open a PR

### Code Style

- Follow existing code conventions
- Use meaningful variable/method names
- Add XML doc comments for public APIs
- Keep methods focused and small

### Testing

- Add unit tests for new functionality
- Ensure existing tests pass
- Test projects are in `tests/`

## Development Setup

```bash
git clone https://github.com/chrissc6/XRay.git
cd XRay
dotnet restore
dotnet build
dotnet test
```

## Questions?

Open an issue or start a discussion. We're happy to help!
