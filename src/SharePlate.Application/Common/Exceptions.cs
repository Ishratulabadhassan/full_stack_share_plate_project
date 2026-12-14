namespace SharePlate.Application.Common;

// Application-level errors. The API's exception middleware turns each into an HTTP status code.
public sealed class NotFoundException(string message) : Exception(message) { }       // 404
public sealed class ForbiddenException(string message) : Exception(message) { }      // 403
public sealed class ConflictException(string message) : Exception(message) { }       // 409
public sealed class AppValidationException(string message) : Exception(message) { }  // 400
